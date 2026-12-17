using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace HyraxDefender.Core
{
    /// <summary>
    /// Live engine switch, like a remaster's "classic graphics" button. Both builds run at
    /// once: the one on screen is Active, the other waits hidden in Standby with its
    /// rendering throttled. On Tab the active build freezes, writes the run record (every
    /// input with its step) for the standby, which replays it to the same moment in a few
    /// milliseconds, takes the same window frame and acknowledges; the active build then
    /// brings it to the front, hides itself and becomes the standby.
    ///
    /// Everything goes through small files in EngineSwitch.DataFolder:
    ///   link_Godot.txt / link_Unity.txt   heartbeat: "pid handle role unix-ms", 4 times a second
    ///   wake_X.txt                        order for X: window state, then the run record (or none)
    ///   ack_X.txt                         X is on screen with the run
    /// A standby quits on its own once the active build's heartbeat stops.
    /// </summary>
    public sealed class EngineLink
    {
        public enum Role { Active, Standby }
        public enum SwitchState { Idle, Waiting, Done, Failed }

        /// <summary>What a standby is asked to show when it wakes.</summary>
        public sealed class WakeOrder
        {
            /// <summary>The run to carry on, or null for the main menu.</summary>
            public RunRecord Run;
            public bool Fullscreen;
            public NativeWindow.Frame Frame;
        }

        public const string StandbyArgument = "--standby";

        const double HeartbeatSeconds = 0.25;
        const double StaleSeconds = 3;
        const double SwitchTimeoutSeconds = 5;
        const double OrphanSeconds = 30;
        const double RelaunchSeconds = 30;
        const int MaxLaunches = 3;

        public string Engine { get; }
        public string Other { get; }
        public Role CurrentRole { get; private set; }
        public SwitchState State { get; private set; }
        public string FailReason { get; private set; }
        /// <summary>Set for a standby whose active build is gone: the engine should quit.</summary>
        public bool ShouldQuit { get; private set; }

        readonly string _executablePath;
        readonly bool _canLaunch;
        bool _queued, _queuedFullscreen;
        RunRecord _queuedRun;
        readonly int _pid = Process.GetCurrentProcess().Id;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        double _lastBeat = -1, _lastPeerSeen = -1, _launchedAt = -1, _switchStartedAt;
        int _launches;
        bool _peerSeen, _hidden;
        Peer _peer;

        struct Peer
        {
            public int Pid;
            public long Handle;
            public string Role;
            public bool Fresh;
        }

        EngineLink(string engine, string executablePath, bool standby, bool canLaunch)
        {
            Engine = engine;
            Other = EngineSwitch.Other(engine);
            _executablePath = executablePath;
            _canLaunch = canLaunch;
            CurrentRole = standby ? Role.Standby : Role.Active;
        }

        /// <summary>
        /// Call once when the game boots. canLaunch=false (editors) never starts the other
        /// build; the switch then just reports that the other engine isn't running.
        /// </summary>
        public static EngineLink Start(string engine, string executablePath, IEnumerable<string> args, bool canLaunch)
        {
            bool standby = args != null && args.Any(a => a == StandbyArgument);
            var link = new EngineLink(engine, executablePath, standby, canLaunch);
            try
            {
                Directory.CreateDirectory(EngineSwitch.DataFolder);
                string log = link.Path("log", engine);
                File.WriteAllText(log, "");
                NativeWindow.Log = line => link.Log(line);
                TryDelete(link.Path("wake", engine));
                TryDelete(link.Path("ack", engine));
            }
            catch (Exception) { }
            link.Beat();
            return link;
        }

        double Now => _clock.Elapsed.TotalSeconds;

        /// <summary>Appends a line to log_&lt;engine&gt;.txt in the data folder (for debugging the switch).</summary>
        public void Log(string line)
        {
            try
            {
                File.AppendAllText(Path("log", Engine), $"{Now:0.000} {CurrentRole} {line}\n");
            }
            catch (Exception) { }
        }
        string Path(string kind, string engine) => System.IO.Path.Combine(EngineSwitch.DataFolder, $"{kind}_{engine}.txt");

        /// <summary>True when the other build is up and waiting, so a switch would be instant.</summary>
        public bool OtherReady => _peer.Fresh && _peer.Role == "standby";

        /// <summary>
        /// Call every frame. Returns a wake order when this standby has been asked to take over.
        /// </summary>
        public WakeOrder Tick()
        {
            double now = Now;
            if (now - _lastBeat >= HeartbeatSeconds)
            {
                bool wasReady = OtherReady;
                Beat();
                ReadPeer();
                // A freshly started standby may have grabbed focus on Windows: take it back.
                if (!wasReady && OtherReady && CurrentRole == Role.Active && _launchedAt >= 0 && now - _launchedAt < 60)
                    NativeWindow.Reclaim();
            }

            if (CurrentRole == Role.Standby)
            {
                if (!_hidden && NativeWindow.Find())
                {
                    Log("hiding standby window");
                    NativeWindow.Hide();
                    _hidden = true;
                }
                if (State != SwitchState.Waiting)
                {
                    if (_peerSeen ? now - _lastPeerSeen > StaleSeconds : now > OrphanSeconds)
                        ShouldQuit = true;
                    return TakeWakeOrder();
                }
            }

            if (State == SwitchState.Waiting)
                PollAcknowledgement(now);
            else if (_queued && OtherReady)
            {
                _queued = false;
                BeginSwitch(_queuedRun, _queuedFullscreen);
            }
            // Windows shows a freshly started Unity window, so there the other build starts on the first Tab instead.
            else if (CurrentRole == Role.Active && _canLaunch && !NativeWindow.IsWindows && !_peer.Fresh &&
                     _launches < MaxLaunches && (_launchedAt < 0 || now - _launchedAt > RelaunchSeconds))
                LaunchOther();
            return null;
        }

        /// <summary>
        /// Hands the screen to the other build. run is the live run (null for the menu).
        /// Returns null when the switch has started (freeze the game until State leaves
        /// Waiting), or a message for the player.
        /// </summary>
        public string BeginSwitch(RunRecord run, bool fullscreen)
        {
            if (State == SwitchState.Waiting)
                return null;
            if (CurrentRole != Role.Active)
                return "Busy";
            ReadPeer();
            if (!OtherReady)
            {
                if (_peer.Fresh)
                    return $"{Other} is open in another window";
                if (!_canLaunch || EngineSwitch.FindBuild(Other, _executablePath) == null)
                    return $"{Other} build not found next to this one";
                if (_launchedAt < 0 || Now - _launchedAt > RelaunchSeconds)
                    LaunchOther();
                // Switch by itself once it's up; the record is live, so it carries the run up to that moment.
                _queued = true;
                _queuedRun = run;
                _queuedFullscreen = fullscreen;
                return $"Starting {Other}...";
            }

            NativeWindow.AllowForeground(_peer.Pid);
            NativeWindow.Frame frame = NativeWindow.GetFrame();
            var text = new System.Text.StringBuilder();
            text.Append("fullscreen ").Append(fullscreen ? 1 : 0).Append('\n');
            text.Append("frame ").Append(Num(frame.X)).Append(' ').Append(Num(frame.Y)).Append(' ')
                .Append(Num(frame.Width)).Append(' ').Append(Num(frame.Height)).Append('\n');
            text.Append(run != null ? run.Serialize() : "menu\n");
            try
            {
                TryDelete(Path("ack", Other));
                WriteAtomically(Path("wake", Other), text.ToString());
            }
            catch (Exception e)
            {
                return $"Couldn't reach {Other}: {e.Message}";
            }
            State = SwitchState.Waiting;
            _switchStartedAt = Now;
            Log($"switch to {Other} (pid {_peer.Pid}), frame {Num(frame.X)} {Num(frame.Y)} {Num(frame.Width)} {Num(frame.Height)}");
            return null;
        }

        /// <summary>Returns Done or Failed once after a switch ends, then goes back to Idle.</summary>
        public SwitchState TakeSwitchResult()
        {
            if (State != SwitchState.Done && State != SwitchState.Failed)
                return SwitchState.Idle;
            SwitchState result = State;
            State = SwitchState.Idle;
            return result;
        }

        /// <summary>
        /// The woken standby calls this once its scene is up with the run: it shows its
        /// window and tells the old active build to step back.
        /// </summary>
        public void Acknowledge()
        {
            CurrentRole = Role.Active;
            _hidden = false;
            Log("acknowledge: showing");
            NativeWindow.Show();
            Beat();
            try
            {
                WriteAtomically(Path("ack", Engine), "ok\n");
            }
            catch (Exception) { }
        }

        /// <summary>Call when the game quits: a standby partner then closes too.</summary>
        public void Shutdown()
        {
            TryDelete(Path("link", Engine));
            TryDelete(Path("wake", Other));
        }

        public static void ApplyFrame(WakeOrder order)
        {
            if (!order.Fullscreen && order.Frame.Valid)
                NativeWindow.SetFrame(order.Frame);
        }

        void PollAcknowledgement(double now)
        {
            string ack = Path("ack", Other);
            if (File.Exists(ack))
            {
                TryDelete(ack);
                Log($"acknowledged after {(now - _switchStartedAt) * 1000:0} ms: raising {Other}, hiding");
                NativeWindow.BringToFront(_peer.Pid, _peer.Handle);
                NativeWindow.Hide();
                CurrentRole = Role.Standby;
                _hidden = true;
                _peerSeen = true;
                _lastPeerSeen = now;
                State = SwitchState.Done;
                Beat();
            }
            else if (now - _switchStartedAt > SwitchTimeoutSeconds)
            {
                TryDelete(Path("wake", Other));
                FailReason = $"{Other} didn't answer";
                State = SwitchState.Failed;
            }
        }

        WakeOrder TakeWakeOrder()
        {
            string path = Path("wake", Engine);
            if (!File.Exists(path))
                return null;
            string text;
            try
            {
                text = File.ReadAllText(path);
                File.Delete(path);
            }
            catch (Exception)
            {
                return null; // still being written; next frame
            }
            var order = new WakeOrder { Run = RunRecord.Parse(text) };
            Log(order.Run != null ? $"wake with run at step {order.Run.Steps}" : "wake to menu");
            foreach (string line in text.Split('\n'))
            {
                string[] parts = line.Trim().Split(' ');
                if (parts[0] == "fullscreen" && parts.Length > 1)
                    order.Fullscreen = parts[1] == "1";
                else if (parts[0] == "frame" && parts.Length > 4)
                    order.Frame = new NativeWindow.Frame
                    {
                        X = ParseNum(parts[1]), Y = ParseNum(parts[2]), Width = ParseNum(parts[3]), Height = ParseNum(parts[4]),
                    };
            }
            return order;
        }

        void Beat()
        {
            _lastBeat = Now;
            try
            {
                long ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                string role = CurrentRole == Role.Active ? "active" : "standby";
                File.WriteAllText(Path("link", Engine), $"{_pid} {NativeWindow.Handle} {role} {ms}\n");
            }
            catch (Exception) { }
        }

        void ReadPeer()
        {
            try
            {
                string path = Path("link", Other);
                if (!File.Exists(path))
                {
                    _peer.Fresh = false;
                    if (_peerSeen)
                        _lastPeerSeen = double.NegativeInfinity; // partner shut down cleanly
                    return;
                }
                string[] parts = File.ReadAllText(path).Trim().Split(' ');
                if (parts.Length < 4)
                    return; // half-written; keep what we knew
                long ms = long.Parse(parts[3], CultureInfo.InvariantCulture);
                _peer.Pid = int.Parse(parts[0], CultureInfo.InvariantCulture);
                _peer.Handle = long.Parse(parts[1], CultureInfo.InvariantCulture);
                _peer.Role = parts[2];
                _peer.Fresh = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ms < StaleSeconds * 1000;
                if (_peer.Fresh)
                {
                    _peerSeen = true;
                    _lastPeerSeen = Now;
                }
            }
            catch (Exception)
            {
                // Half-written or unreadable: try again on the next beat.
            }
        }

        void LaunchOther()
        {
            _launchedAt = Now;
            _launches++;
            string target = EngineSwitch.FindBuild(Other, _executablePath);
            if (target == null)
                return;
            try
            {
                if (target.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo("open", $"-n -g -j \"{target}\" --args {StandbyArgument}") { UseShellExecute = false });
                else if (!NativeWindow.LaunchInBackground(target, StandbyArgument))
                    Process.Start(new ProcessStartInfo(target, StandbyArgument)
                    {
                        WorkingDirectory = System.IO.Path.GetDirectoryName(target),
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Minimized,
                    });
            }
            catch (Exception) { }
        }

        static void WriteAtomically(string path, string text)
        {
            string temp = path + ".tmp";
            File.WriteAllText(temp, text);
            TryDelete(path);
            File.Move(temp, path);
        }

        static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception) { }
        }

        static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static double ParseNum(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
    }
}
