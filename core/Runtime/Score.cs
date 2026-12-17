using System;

namespace HyraxDefender.Core
{
    /// <summary>End-of-run summary shown on the results screen.</summary>
    public sealed class RunResults
    {
        public string StageId = "";
        public string StageName = "";
        public bool Cleared;
        public int Score;
        public float Accuracy;
        public int AccuracyBonus;
        public int MaxCombo;
        public int ComboBonus;
        public int Saved;
        public int Spawned;
        public int SaveBonus;
        public int FinalScore;
        /// <summary>0-based place on the high-score board, or -1 if it didn't make it.</summary>
        public int Rank = -1;
        public int Best;
        public int LivesLeft;
        /// <summary>Letter grade: S, A, B, C or D.</summary>
        public string Grade = "D";
        public string Difficulty = "";
        /// <summary>Players in the run (1, or 2 in co-op), with each one's points and accuracy.</summary>
        public int Players = 1;
        public int[] PlayerPoints = new int[2];
        public float[] PlayerAccuracy = new float[2];
        /// <summary>Name of the difficulty this clear unlocked ("Medium", "Hard"), or null.</summary>
        public string Unlocked;
    }

    /// <summary>Score, combo, lives, ammo and run statistics. Views listen to its events.</summary>
    public sealed class ScoreKeeper
    {
        public const int MaxLives = 3;
        public const int MaxAmmo = 8;
        public const float ReloadTime = 0.5f;
        /// <summary>Every Nth hyrax lost to a predator or rock costs a life.</summary>
        public const int CapturesPerLife = 3;
        public const int ComboPerMultiplier = 5;
        public const int MaxMultiplier = 8;
        public const int SavePoints = 50;
        public const int SpookPenalty = 100;
        public const int AccuracyBonusMax = 2000;
        public const int ComboBonusPer = 25;
        public const int SaveBonusPer = 100;

        public event Action<int> ScoreChanged;
        public event Action<int, int> ComboChanged;
        public event Action<int> LivesChanged;
        public event Action<int, int> AmmoChanged;
        public event Action<bool> ReloadStateChanged;
        public event Action Damaged;
        public event Action RushStarted;
        public event Action<RunResults> RunEnded;
        /// <summary>Pellets changed for one player (0 or 1): player, ammo, max.</summary>
        public event Action<int, int, int> PlayerAmmoChanged;
        /// <summary>Reload started or finished for one player.</summary>
        public event Action<int, bool> PlayerReloadChanged;

        public bool RunActive { get; private set; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int Lives { get; private set; } = MaxLives;
        /// <summary>Player 1's pellets (see AmmoOf for player 2).</summary>
        public int Ammo => _ammo[0];
        public bool Reloading => _reloading[0];
        public int ShotsFired => _shots[0] + _shots[1];
        public int ShotsHit => _hits[0] + _hits[1];
        public int Players { get; }
        public int AmmoOf(int player) => _ammo[player];
        public bool ReloadingOf(int player) => _reloading[player];
        public int PointsOf(int player) => _points[player];
        /// <summary>Alarm whistles in the team's inventory (power-up, used any time).</summary>
        public int Whistles { get; private set; }
        public const int MaxWhistles = 2;
        /// <summary>Simulated time until which pellets are free (water gourd).</summary>
        public float BottomlessUntil { get; private set; } = -1f;
        public bool Bottomless(float now) => now < BottomlessUntil;
        public int HyraxesSpawned { get; private set; }
        public int HyraxesSaved { get; private set; }
        public int HyraxesCaptured { get; private set; }
        public RunResults Results { get; private set; }

        readonly StageDef _stage;
        readonly HighScores _highScores;
        readonly int[] _ammo = { MaxAmmo, MaxAmmo };
        readonly bool[] _reloading = new bool[2];
        readonly float[] _reloadDoneAt = { -1f, -1f };
        readonly int[] _shots = new int[2], _hits = new int[2], _points = new int[2];
        float _now;

        internal ScoreKeeper(StageDef stage, HighScores highScores, int players = 1)
        {
            _stage = stage;
            _highScores = highScores;
            Players = Math.Clamp(players, 1, 2);
        }

        public int Multiplier => Math.Min(1 + Combo / ComboPerMultiplier, MaxMultiplier);
        public float Accuracy => ShotsFired == 0 ? 0f : (float)ShotsHit / ShotsFired;

        internal void Start()
        {
            RunActive = true;
            ScoreChanged?.Invoke(Score);
            ComboChanged?.Invoke(Combo, Multiplier);
            LivesChanged?.Invoke(Lives);
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
            ReloadStateChanged?.Invoke(Reloading);
            for (int p = 0; p < Players; p++)
            {
                PlayerAmmoChanged?.Invoke(p, _ammo[p], MaxAmmo);
                PlayerReloadChanged?.Invoke(p, _reloading[p]);
            }
        }

        /// <summary>Spends one flash-pellet. False if the player can't shoot right now.</summary>
        internal bool TryFire(int player = 0)
        {
            if (!RunActive || player >= Players || _reloading[player] || _ammo[player] <= 0)
                return false;
            if (!Bottomless(_now))
                _ammo[player]--;
            _shots[player]++;
            EmitAmmo(player);
            return true;
        }

        internal void StartReload(float now, int player = 0)
        {
            if (!RunActive || player >= Players || _reloading[player] || _ammo[player] == MaxAmmo)
                return;
            _reloading[player] = true;
            _reloadDoneAt[player] = now + ReloadTime;
            EmitReload(player);
        }

        internal void Step(float now)
        {
            _now = now;
            if (!RunActive)
                return;
            for (int p = 0; p < Players; p++)
            {
                if (!_reloading[p] || now < _reloadDoneAt[p])
                    continue;
                _reloading[p] = false;
                _ammo[p] = MaxAmmo;
                EmitReload(p);
                EmitAmmo(p);
            }
        }

        void EmitAmmo(int player)
        {
            if (player == 0)
                AmmoChanged?.Invoke(_ammo[0], MaxAmmo);
            PlayerAmmoChanged?.Invoke(player, _ammo[player], MaxAmmo);
        }

        void EmitReload(int player)
        {
            if (player == 0)
                ReloadStateChanged?.Invoke(_reloading[0]);
            PlayerReloadChanged?.Invoke(player, _reloading[player]);
        }

        /// <summary>Water gourd: free pellets for a few seconds.</summary>
        internal void StartBottomless(float now, float seconds) => BottomlessUntil = now + seconds;

        internal bool AddWhistle()
        {
            if (!RunActive || Whistles >= MaxWhistles)
                return false;
            Whistles++;
            return true;
        }

        internal bool TryUseWhistle()
        {
            if (!RunActive || Whistles <= 0)
                return false;
            Whistles--;
            return true;
        }

        internal void Miss()
        {
            if (RunActive)
                BreakCombo();
        }

        /// <summary>A threat (or pickup) was tagged by a player. Returns the points awarded.</summary>
        internal int Tag(int points, int player = 0)
        {
            if (!RunActive)
                return 0;
            _hits[Math.Clamp(player, 0, 1)]++;
            AddCombo();
            int awarded = AddScore(points * Multiplier);
            _points[Math.Clamp(player, 0, 1)] += awarded;
            return awarded;
        }

        internal void HyraxSpawned()
        {
            if (RunActive)
                HyraxesSpawned++;
        }

        internal int HyraxSaved()
        {
            if (!RunActive)
                return 0;
            HyraxesSaved++;
            AddCombo();
            return AddScore(SavePoints * Multiplier);
        }

        internal int HyraxSpooked()
        {
            if (!RunActive)
                return 0;
            BreakCombo();
            return AddScore(-SpookPenalty);
        }

        internal void HyraxCaptured()
        {
            if (!RunActive)
                return;
            HyraxesCaptured++;
            BreakCombo();
            if (HyraxesCaptured % CapturesPerLife == 0)
                LoseLife();
        }

        internal void TakeDamage()
        {
            if (!RunActive)
                return;
            BreakCombo();
            Damaged?.Invoke();
            LoseLife();
        }

        /// <summary>Gives a life back. False (nothing changes) when lives are already full.</summary>
        internal bool GainLife()
        {
            if (!RunActive || Lives >= MaxLives)
                return false;
            Lives++;
            LivesChanged?.Invoke(Lives);
            return true;
        }

        /// <summary>Instantly refills every player's flash-pellets (and cancels reloads in progress).</summary>
        internal void RefillAmmo()
        {
            if (!RunActive)
                return;
            for (int p = 0; p < Players; p++)
            {
                if (_reloading[p])
                {
                    _reloading[p] = false;
                    EmitReload(p);
                }
                _ammo[p] = MaxAmmo;
                EmitAmmo(p);
            }
        }

        /// <summary>Letter grade from saves, accuracy and lives left; a failed stage is C at best.</summary>
        public static string GradeFor(RunResults r)
        {
            float saved = r.Spawned == 0 ? 0f : (float)r.Saved / r.Spawned;
            float grade = 0.5f * saved + 0.3f * r.Accuracy + 0.2f * r.LivesLeft / MaxLives;
            if (!r.Cleared)
                grade = MathF.Min(grade, 0.45f);
            return grade >= 0.85f ? "S" : grade >= 0.72f ? "A" : grade >= 0.58f ? "B" : grade >= 0.42f ? "C" : "D";
        }

        internal void NotifyRush()
        {
            if (RunActive)
                RushStarted?.Invoke();
        }

        internal void End(bool cleared)
        {
            if (!RunActive)
                return;
            RunActive = false;
            var results = new RunResults
            {
                StageId = _stage.Id,
                StageName = _stage.DisplayName,
                Cleared = cleared,
                Score = Score,
                Accuracy = Accuracy,
                AccuracyBonus = (int)MathF.Round(Accuracy * AccuracyBonusMax, MidpointRounding.AwayFromZero),
                MaxCombo = MaxCombo,
                ComboBonus = MaxCombo * ComboBonusPer,
                Saved = HyraxesSaved,
                Spawned = HyraxesSpawned,
                SaveBonus = HyraxesSaved * SaveBonusPer,
                LivesLeft = Lives,
                Difficulty = _stage.Difficulty,
                Players = Players,
            };
            for (int p = 0; p < 2; p++)
            {
                results.PlayerPoints[p] = _points[p];
                results.PlayerAccuracy[p] = _shots[p] == 0 ? 0f : (float)_hits[p] / _shots[p];
            }
            if (cleared && _highScores != null) // bot and test runs never unlock anything
                results.Unlocked = Progression.RecordClear(_stage);
            results.Grade = GradeFor(results);
            results.FinalScore = results.Score + results.AccuracyBonus + results.ComboBonus + results.SaveBonus;
            if (_highScores != null && results.FinalScore > 0)
            {
                results.Rank = _highScores.Submit(_stage.Id, results.FinalScore);
                results.Best = _highScores.GetBest(_stage.Id);
            }
            else if (_highScores != null)
            {
                results.Best = _highScores.GetBest(_stage.Id);
            }
            Results = results;
            RunEnded?.Invoke(results);
        }

        int AddScore(int amount)
        {
            int before = Score;
            Score = Math.Max(Score + amount, 0);
            ScoreChanged?.Invoke(Score);
            return Score - before;
        }

        /// <summary>Sends every current value again, for a view that subscribes mid-run.</summary>
        public void EmitAll()
        {
            ScoreChanged?.Invoke(Score);
            ComboChanged?.Invoke(Combo, Multiplier);
            LivesChanged?.Invoke(Lives);
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
            ReloadStateChanged?.Invoke(Reloading);
            for (int p = 0; p < Players; p++)
            {
                PlayerAmmoChanged?.Invoke(p, _ammo[p], MaxAmmo);
                PlayerReloadChanged?.Invoke(p, _reloading[p]);
            }
        }

        void AddCombo()
        {
            Combo++;
            MaxCombo = Math.Max(MaxCombo, Combo);
            ComboChanged?.Invoke(Combo, Multiplier);
        }

        void BreakCombo()
        {
            if (Combo == 0)
                return;
            Combo = 0;
            ComboChanged?.Invoke(Combo, Multiplier);
        }

        void LoseLife()
        {
            Lives = Math.Max(Lives - 1, 0);
            LivesChanged?.Invoke(Lives);
            if (Lives == 0)
                End(false);
        }
    }
}
