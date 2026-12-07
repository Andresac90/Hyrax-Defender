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
    }

    /// <summary>Score, combo, lives, ammo and run statistics. Views listen to its events.</summary>
    public sealed class ScoreKeeper
    {
        public const int MaxLives = 3;
        public const int MaxAmmo = 8;
        public const float ReloadTime = 0.6f;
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

        public bool RunActive { get; private set; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int Lives { get; private set; } = MaxLives;
        public int Ammo { get; private set; } = MaxAmmo;
        public bool Reloading { get; private set; }
        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }
        public int HyraxesSpawned { get; private set; }
        public int HyraxesSaved { get; private set; }
        public int HyraxesCaptured { get; private set; }
        public RunResults Results { get; private set; }

        readonly StageDef _stage;
        readonly HighScores _highScores;
        float _reloadDoneAt = -1f;

        internal ScoreKeeper(StageDef stage, HighScores highScores)
        {
            _stage = stage;
            _highScores = highScores;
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
        }

        /// <summary>Spends one flash-pellet. False if the player can't shoot right now.</summary>
        internal bool TryFire()
        {
            if (!RunActive || Reloading || Ammo <= 0)
                return false;
            Ammo--;
            ShotsFired++;
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
            return true;
        }

        internal void StartReload(float now)
        {
            if (!RunActive || Reloading || Ammo == MaxAmmo)
                return;
            Reloading = true;
            _reloadDoneAt = now + ReloadTime;
            ReloadStateChanged?.Invoke(true);
        }

        internal void Step(float now)
        {
            if (!Reloading || now < _reloadDoneAt || !RunActive)
                return;
            Reloading = false;
            Ammo = MaxAmmo;
            ReloadStateChanged?.Invoke(false);
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
        }

        internal void Miss()
        {
            if (RunActive)
                BreakCombo();
        }

        /// <summary>A threat was tagged. Returns the points awarded.</summary>
        internal int Tag(int points)
        {
            if (!RunActive)
                return 0;
            ShotsHit++;
            AddCombo();
            return AddScore(points * Multiplier);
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

        /// <summary>Instantly refills the flash-pellets (and cancels a reload in progress).</summary>
        internal void RefillAmmo()
        {
            if (!RunActive)
                return;
            if (Reloading)
            {
                Reloading = false;
                ReloadStateChanged?.Invoke(false);
            }
            Ammo = MaxAmmo;
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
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
            };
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
