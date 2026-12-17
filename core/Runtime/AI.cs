using System;
using System.Collections.Generic;

namespace HyraxDefender.Core
{
    // The NPC AI toolkit. Everything runs on the core's fixed steps and seeded dice, so
    // Godot and Unity make the same decisions. Who uses what:
    //   hyraxes   - StateMachine + HearingSensor
    //   predators - behaviour tree (Bt*) + VisionSensor + NearMissSensor + NavGrid (A*) + PathFollower
    //   eagles    - Flock (boids) when they come as a flock
    //   F1        - DebugLine draws all of it over the level

    // ---- Finite state machine

    /// <summary>One state of a finite state machine: what to do on entry, every step and on exit.</summary>
    public sealed class State<T>
    {
        public readonly string Name;
        readonly Action<T> _enter, _exit;
        readonly Action<T, float> _tick;

        public State(string name, Action<T> enter = null, Action<T, float> tick = null, Action<T> exit = null)
        {
            Name = name; _enter = enter; _tick = tick; _exit = exit;
        }

        internal void Enter(T owner) => _enter?.Invoke(owner);
        internal void Tick(T owner, float dt) => _tick?.Invoke(owner, dt);
        internal void Exit(T owner) => _exit?.Invoke(owner);
    }

    /// <summary>One current state at a time; the owner switches states from inside its ticks.</summary>
    public sealed class StateMachine<T>
    {
        readonly T _owner;
        public State<T> Current { get; private set; }
        /// <summary>Seconds spent in the current state.</summary>
        public float TimeInState { get; private set; }
        public string CurrentName => Current?.Name ?? "-";

        public StateMachine(T owner) { _owner = owner; }

        public void ChangeTo(State<T> next)
        {
            if (next == null || next == Current)
                return;
            Current?.Exit(_owner);
            Current = next;
            TimeInState = 0f;
            next.Enter(_owner);
        }

        public void Tick(float dt)
        {
            TimeInState += dt;
            Current?.Tick(_owner, dt);
        }

        public bool Is(State<T> state) => Current == state;
    }

    // ---- Behaviour tree

    public enum BtStatus { Success, Failure, Running }

    /// <summary>A behaviour tree node, ticked every step with the agent it decides for.</summary>
    public abstract class BtNode<T>
    {
        public readonly string Name;
        protected BtNode(string name) { Name = name; }
        public abstract BtStatus Tick(T agent, float dt);
    }

    /// <summary>Tries children in order; succeeds (or keeps running) with the first that doesn't fail.</summary>
    public sealed class BtSelector<T> : BtNode<T>
    {
        readonly BtNode<T>[] _children;
        public BtSelector(string name, params BtNode<T>[] children) : base(name) { _children = children; }

        public override BtStatus Tick(T agent, float dt)
        {
            foreach (var child in _children)
            {
                var status = child.Tick(agent, dt);
                if (status != BtStatus.Failure)
                    return status;
            }
            return BtStatus.Failure;
        }
    }

    /// <summary>Runs children in order; fails at the first failure, succeeds when all succeed.</summary>
    public sealed class BtSequence<T> : BtNode<T>
    {
        readonly BtNode<T>[] _children;
        public BtSequence(string name, params BtNode<T>[] children) : base(name) { _children = children; }

        public override BtStatus Tick(T agent, float dt)
        {
            foreach (var child in _children)
            {
                var status = child.Tick(agent, dt);
                if (status != BtStatus.Success)
                    return status;
            }
            return BtStatus.Success;
        }
    }

    /// <summary>Leaf that checks something about the agent (or its sensors).</summary>
    public sealed class BtCondition<T> : BtNode<T>
    {
        readonly Func<T, bool> _test;
        public BtCondition(string name, Func<T, bool> test) : base(name) { _test = test; }
        public override BtStatus Tick(T agent, float dt) => _test(agent) ? BtStatus.Success : BtStatus.Failure;
    }

    /// <summary>Leaf that makes the agent do something; returns Running while it's not done.</summary>
    public sealed class BtAction<T> : BtNode<T>
    {
        readonly Func<T, float, BtStatus> _run;
        readonly Action<T, string> _onRun;
        public BtAction(string name, Func<T, float, BtStatus> run, Action<T, string> onRun = null) : base(name)
        {
            _run = run;
            _onRun = onRun;
        }

        public override BtStatus Tick(T agent, float dt)
        {
            _onRun?.Invoke(agent, Name); // lets the agent show which leaf is active (debug label)
            return _run(agent, dt);
        }
    }

    // ---- Sensors

    /// <summary>Sight: a cone in front of the agent, limited by range.</summary>
    public readonly struct VisionSensor
    {
        public readonly float Range;
        public readonly float HalfAngle; // radians

        public VisionSensor(float range, float halfAngleDegrees)
        {
            Range = range;
            HalfAngle = halfAngleDegrees * MathF.PI / 180f;
        }

        public bool CanSee(Vec3 eye, Vec3 facing, Vec3 target)
        {
            Vec3 to = (target - eye).Flat;
            float distance = to.Length;
            if (distance > Range)
                return false;
            if (distance < 0.5f)
                return true;
            float cos = Vec3.Dot(to / distance, facing.Flat.Normalized);
            return cos >= MathF.Cos(HalfAngle);
        }
    }

    /// <summary>Hearing: anything inside the radius, in every direction.</summary>
    public readonly struct HearingSensor
    {
        public readonly float Radius;
        public HearingSensor(float radius) { Radius = radius; }
        public bool Hears(Vec3 ear, Vec3 source) => (source - ear).Flat.LengthSquared <= Radius * Radius;
    }

    /// <summary>Feels a flash-pellet whizz past: the shot's ray came within <c>margin</c> of the centre.</summary>
    public static class NearMissSensor
    {
        public static bool Felt(in ShotTrace shot, Vec3 center, float margin)
        {
            Vec3 offset = center - shot.Origin;
            float along = Vec3.Dot(offset, shot.Direction);
            if (along < 0f)
                return false;
            Vec3 closest = shot.Origin + shot.Direction * along;
            return Vec3.Distance(closest, center) <= margin;
        }
    }

    /// <summary>A shot as the NPCs perceive it (for near-miss sensing).</summary>
    public readonly struct ShotTrace
    {
        public readonly Vec3 Origin, Direction;
        public readonly int Step;
        public readonly Actor Hit;
        public ShotTrace(Vec3 origin, Vec3 direction, int step, Actor hit)
        {
            Origin = origin; Direction = direction; Step = step; Hit = hit;
        }
    }

    // ---- Pathfinding (A*)

    /// <summary>Something round the ground predators must walk around (a rock, a refuge).</summary>
    public readonly struct Obstacle
    {
        public readonly Vec3 Center;
        public readonly float Radius;
        public Obstacle(Vec3 center, float radius) { Center = center.WithY(0f); Radius = radius; }
    }

    /// <summary>
    /// A* on a grid laid over start and goal: 8-way moves, octile heuristic, cells inside an
    /// obstacle (grown by the walker's radius) blocked. The cell path is then string-pulled.
    /// </summary>
    public static class NavGrid
    {
        const float Cell = 0.8f;
        const float Margin = 7f;
        const int MaxCells = 72;

        public static List<Vec3> FindPath(Vec3 start, Vec3 goal, IReadOnlyList<Obstacle> obstacles, float walkerRadius)
        {
            start = start.WithY(0f);
            goal = goal.WithY(0f);
            float minX = MathF.Min(start.X, goal.X) - Margin, minZ = MathF.Min(start.Z, goal.Z) - Margin;
            int width = Math.Min(MaxCells, (int)MathF.Ceiling((MathF.Abs(start.X - goal.X) + 2f * Margin) / Cell) + 1);
            int depth = Math.Min(MaxCells, (int)MathF.Ceiling((MathF.Abs(start.Z - goal.Z) + 2f * Margin) / Cell) + 1);

            // Only the obstacles that touch this area matter.
            var near = new List<Obstacle>();
            foreach (var o in obstacles)
                if (o.Center.X + o.Radius > minX && o.Center.X - o.Radius < minX + width * Cell &&
                    o.Center.Z + o.Radius > minZ && o.Center.Z - o.Radius < minZ + depth * Cell)
                    near.Add(o);
            if (near.Count == 0 || SegmentClear(start, goal, near, walkerRadius))
                return new List<Vec3> { start, goal };

            var blocked = new bool[width, depth];
            for (int x = 0; x < width; x++)
                for (int z = 0; z < depth; z++)
                    blocked[x, z] = !PointClear(CellCenter(x, z, minX, minZ), near, walkerRadius);

            (int x, int z) s = ToCell(start, minX, minZ, width, depth), g = ToCell(goal, minX, minZ, width, depth);
            s = NearestOpen(s, blocked, width, depth);
            g = NearestOpen(g, blocked, width, depth);

            var cost = new float[width, depth];
            var from = new int[width, depth];
            var closed = new bool[width, depth];
            for (int x = 0; x < width; x++)
                for (int z = 0; z < depth; z++)
                {
                    cost[x, z] = float.MaxValue;
                    from[x, z] = -1;
                }
            var open = new List<(int x, int z, float f)>();
            cost[s.x, s.z] = 0f;
            open.Add((s.x, s.z, Heuristic(s, g)));
            bool found = false;
            while (open.Count > 0)
            {
                // shortcut: linear scan for the lowest f; fine for these small grids, use a heap if they grow.
                int best = 0;
                for (int i = 1; i < open.Count; i++)
                    if (open[i].f < open[best].f)
                        best = i;
                var (cx, cz, _) = open[best];
                open.RemoveAt(best);
                if (closed[cx, cz])
                    continue;
                closed[cx, cz] = true;
                if (cx == g.x && cz == g.z)
                {
                    found = true;
                    break;
                }
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (dx == 0 && dz == 0)
                            continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (nx < 0 || nz < 0 || nx >= width || nz >= depth || blocked[nx, nz] || closed[nx, nz])
                            continue;
                        if (dx != 0 && dz != 0 && (blocked[cx + dx, cz] || blocked[cx, cz + dz]))
                            continue; // don't cut corners
                        float step = dx != 0 && dz != 0 ? 1.41421356f : 1f;
                        float next = cost[cx, cz] + step;
                        if (next >= cost[nx, nz])
                            continue;
                        cost[nx, nz] = next;
                        from[nx, nz] = cx * depth + cz;
                        open.Add((nx, nz, next + Heuristic((nx, nz), g)));
                    }
            }
            if (!found)
                return new List<Vec3> { start, goal };

            var cells = new List<Vec3>();
            for (int c = g.x * depth + g.z; c >= 0; c = from[c / depth, c % depth])
            {
                cells.Add(CellCenter(c / depth, c % depth, minX, minZ));
                if (c / depth == s.x && c % depth == s.z)
                    break;
            }
            cells.Reverse();
            cells[0] = start;
            cells[cells.Count - 1] = goal;
            return Smooth(cells, near, walkerRadius);
        }

        /// <summary>Drops waypoints that can be skipped with a clear straight line (string pulling).</summary>
        static List<Vec3> Smooth(List<Vec3> points, List<Obstacle> obstacles, float radius)
        {
            var result = new List<Vec3> { points[0] };
            int anchor = 0;
            while (anchor < points.Count - 1)
            {
                int furthest = anchor + 1;
                for (int i = points.Count - 1; i > anchor + 1; i--)
                    if (SegmentClear(points[anchor], points[i], obstacles, radius))
                    {
                        furthest = i;
                        break;
                    }
                result.Add(points[furthest]);
                anchor = furthest;
            }
            return result;
        }

        public static bool SegmentClear(Vec3 a, Vec3 b, IReadOnlyList<Obstacle> obstacles, float radius)
        {
            Vec3 ab = (b - a).Flat;
            float lengthSquared = ab.LengthSquared;
            foreach (var o in obstacles)
            {
                float t = lengthSquared < 1e-6f ? 0f : Ease.Clamp01(Vec3.Dot((o.Center - a).Flat, ab) / lengthSquared);
                Vec3 closest = a.Flat + ab * t;
                float r = o.Radius + radius;
                if ((o.Center - closest).Flat.LengthSquared < r * r)
                    return false;
            }
            return true;
        }

        static bool PointClear(Vec3 p, List<Obstacle> obstacles, float radius)
        {
            foreach (var o in obstacles)
            {
                float r = o.Radius + radius;
                if ((o.Center - p).Flat.LengthSquared < r * r)
                    return false;
            }
            return true;
        }

        static Vec3 CellCenter(int x, int z, float minX, float minZ) => new Vec3(minX + (x + 0.5f) * Cell, 0f, minZ + (z + 0.5f) * Cell);

        static (int, int) ToCell(Vec3 p, float minX, float minZ, int width, int depth) =>
            (Math.Clamp((int)((p.X - minX) / Cell), 0, width - 1), Math.Clamp((int)((p.Z - minZ) / Cell), 0, depth - 1));

        static float Heuristic((int x, int z) a, (int x, int z) b)
        {
            int dx = Math.Abs(a.x - b.x), dz = Math.Abs(a.z - b.z);
            return Math.Max(dx, dz) + 0.41421356f * Math.Min(dx, dz); // octile distance
        }

        static (int, int) NearestOpen((int x, int z) c, bool[,] blocked, int width, int depth)
        {
            if (!blocked[c.x, c.z])
                return c;
            for (int r = 1; r < Math.Max(width, depth); r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                    {
                        int x = c.x + dx, z = c.z + dz;
                        if (x >= 0 && z >= 0 && x < width && z < depth && !blocked[x, z])
                            return (x, z);
                    }
            return c;
        }
    }

    // ---- Path following

    /// <summary>Walks a list of waypoints, moving on to the next one when close to the current.</summary>
    public sealed class PathFollower
    {
        const float ArriveRadius = 0.7f;
        public List<Vec3> Path { get; private set; } = new List<Vec3>();
        public int Index { get; private set; }

        public void SetPath(List<Vec3> path)
        {
            Path = path ?? new List<Vec3>();
            Index = Path.Count > 1 ? 1 : 0;
        }

        public bool Done => Index >= Path.Count;

        /// <summary>Moves <paramref name="position"/> along the path by up to speed*dt; returns the new position.</summary>
        public Vec3 Follow(Vec3 position, float speed, float dt, float height)
        {
            float budget = speed * dt;
            while (!Done && budget > 0f)
            {
                Vec3 target = Path[Index].WithY(height);
                float distance = Vec3.Distance(position, target);
                if (distance <= ArriveRadius && Index < Path.Count - 1)
                {
                    Index++;
                    continue;
                }
                float move = MathF.Min(budget, distance);
                position = Vec3.MoveToward(position, target, move);
                budget -= move;
                if (move >= distance && Index < Path.Count - 1)
                    Index++;
                else
                    break;
            }
            return position;
        }

        /// <summary>Where the follower is heading right now (for facing).</summary>
        public Vec3 CurrentTarget(Vec3 fallback) => Done || Path.Count == 0 ? fallback : Path[Math.Min(Index, Path.Count - 1)];
    }

    // ---- Flocking (boids)

    /// <summary>Birds hunting one prey with Reynolds' boids: separation, alignment, cohesion, plus seek.</summary>
    public sealed class Flock
    {
        public const float NeighbourRadius = 6f;
        public const float SeparationRadius = 2.4f;
        public const float SeparationWeight = 2.2f, AlignmentWeight = 0.6f, CohesionWeight = 0.5f, SeekWeight = 1.3f;

        public readonly List<Predator> Members = new List<Predator>();

        /// <summary>Steering acceleration for one member toward <paramref name="goal"/>.</summary>
        public Vec3 Steer(Predator self, Vec3 goal, float maxSpeed)
        {
            Vec3 separation = Vec3.Zero, alignment = Vec3.Zero, center = Vec3.Zero;
            int neighbours = 0;
            foreach (var other in Members)
            {
                if (other == self || other.State == Predator.Mode.Fleeing || other.Removed)
                    continue;
                Vec3 offset = self.Position - other.Position;
                float distance = offset.Length;
                if (distance > NeighbourRadius)
                    continue;
                neighbours++;
                alignment += other.Velocity;
                center += other.Position;
                if (distance < SeparationRadius && distance > 1e-4f)
                    separation += offset / (distance * distance); // stronger the closer they are
            }
            Vec3 seek = (goal - self.Position).Normalized * maxSpeed - self.Velocity;
            Vec3 steer = seek * SeekWeight + separation * SeparationWeight * maxSpeed;
            if (neighbours > 0)
            {
                Vec3 averageVelocity = alignment / neighbours;
                Vec3 cohesion = (center / neighbours - self.Position).Normalized * maxSpeed - self.Velocity;
                steer += (averageVelocity - self.Velocity) * AlignmentWeight + cohesion * CohesionWeight;
            }
            return steer;
        }
    }

    // ---- Debug view

    public enum DebugKind { Path, Vision, Hearing, Flock, Evade }

    /// <summary>A line segment for the AI debug overlay (core space).</summary>
    public readonly struct DebugLine
    {
        public readonly Vec3 From, To;
        public readonly DebugKind Kind;
        public DebugLine(Vec3 from, Vec3 to, DebugKind kind) { From = from; To = to; Kind = kind; }

        /// <summary>Colour per technique, the same in both engines.</summary>
        public Rgb Color => Kind switch
        {
            DebugKind.Path => new Rgb(0.2f, 0.95f, 1f),
            DebugKind.Vision => new Rgb(1f, 0.85f, 0.2f),
            DebugKind.Hearing => new Rgb(0.55f, 1f, 0.45f),
            DebugKind.Flock => new Rgb(1f, 0.45f, 0.9f),
            _ => new Rgb(1f, 0.35f, 0.25f),
        };

        internal static void Circle(List<DebugLine> lines, Vec3 center, float radius, DebugKind kind, int segments = 24)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * MathF.PI * 2f / segments, a1 = (i + 1) * MathF.PI * 2f / segments;
                lines.Add(new DebugLine(center + new Vec3(MathF.Cos(a0), 0f, MathF.Sin(a0)) * radius,
                                        center + new Vec3(MathF.Cos(a1), 0f, MathF.Sin(a1)) * radius, kind));
            }
        }

        internal static void Cone(List<DebugLine> lines, Vec3 eye, Vec3 facing, VisionSensor sensor)
        {
            Vec3 f = facing.Flat.Normalized;
            Vec3 right = Vec3.Cross(Vec3.Up, f);
            float range = MathF.Min(sensor.Range, 12f); // drawn shorter so it doesn't fill the screen
            Vec3 Edge(float a) => eye + (f * MathF.Cos(a) + right * MathF.Sin(a)) * range;
            const int arc = 8;
            lines.Add(new DebugLine(eye, Edge(-sensor.HalfAngle), DebugKind.Vision));
            lines.Add(new DebugLine(eye, Edge(sensor.HalfAngle), DebugKind.Vision));
            for (int i = 0; i < arc; i++)
                lines.Add(new DebugLine(Edge(-sensor.HalfAngle + 2f * sensor.HalfAngle * i / arc),
                                        Edge(-sensor.HalfAngle + 2f * sensor.HalfAngle * (i + 1) / arc), DebugKind.Vision));
        }
    }
}
