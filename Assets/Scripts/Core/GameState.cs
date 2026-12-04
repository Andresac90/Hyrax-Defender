using System;
using System.Collections;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>Everything the results screen shows at the end of a run.</summary>
    public struct RunResults
    {
        public string stageName;
        public bool cleared;
        public int score;
        public float accuracy;
        public int accuracyBonus;
        public int maxCombo;
        public int comboBonus;
        public int saved;
        public int spawned;
        public int saveBonus;
        public int finalScore;
        public int rank;
        public int best;
    }

    /// <summary>
    /// Global run state. Owns score, combo, lives, ammo and run statistics so the level,
    /// actors and HUD talk through events instead of referencing each other directly.
    /// Created automatically before the first scene loads and kept across scenes
    /// (Godot: autoload "GameState").
    /// </summary>
    public class GameState : MonoBehaviour
    {
        public static GameState Instance { get; private set; }

        public event Action<int> ScoreChanged;
        public event Action<int, int> ComboChanged;        // combo, multiplier
        public event Action<int> LivesChanged;
        public event Action<int, int> AmmoChanged;         // ammo, max ammo
        public event Action<bool> ReloadStateChanged;
        public event Action Damaged;
        public event Action RushStarted;
        public event Action<RunResults> RunEnded;

        public const int MaxLives = 3;
        public const int MaxAmmo = 6;
        public const float ReloadTime = 0.8f;
        /// <summary>Every Nth hyrax lost to a predator or rock costs a life.</summary>
        public const int CapturesPerLife = 3;
        public const int ComboPerMultiplier = 5;
        public const int MaxMultiplier = 8;

        public const int SavePoints = 50;
        public const int SpookPenalty = 100;

        // End-of-run bonuses (accuracy, highest combo, total hyraxes saved).
        public const int AccuracyBonus = 2000;
        public const int ComboBonus = 25;
        public const int SaveBonus = 100;

        /// <summary>Stage picked in the main menu. The level falls back to its own default when null.</summary>
        public StageData Stage { get; set; }
        public bool RunActive { get; private set; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int MaxComboReached { get; private set; }
        public int Lives { get; private set; } = MaxLives;
        public int Ammo { get; private set; } = MaxAmmo;
        public bool Reloading { get; private set; }
        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }
        public int HyraxesSpawned { get; private set; }
        public int HyraxesSaved { get; private set; }
        public int HyraxesCaptured { get; private set; }

        // Incremented every run so a reload started in an old run can't finish in a new one.
        int _runId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            var go = new GameObject(nameof(GameState));
            Instance = go.AddComponent<GameState>();
            DontDestroyOnLoad(go);
        }

        public void StartRun(StageData newStage)
        {
            Stage = newStage;
            _runId++;
            StopAllCoroutines();
            RunActive = true;
            Score = 0;
            Combo = 0;
            MaxComboReached = 0;
            Lives = MaxLives;
            Ammo = MaxAmmo;
            Reloading = false;
            ShotsFired = 0;
            ShotsHit = 0;
            HyraxesSpawned = 0;
            HyraxesSaved = 0;
            HyraxesCaptured = 0;
            ScoreChanged?.Invoke(Score);
            ComboChanged?.Invoke(Combo, Multiplier);
            LivesChanged?.Invoke(Lives);
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
            ReloadStateChanged?.Invoke(Reloading);
        }

        public int Multiplier => Mathf.Min(1 + Combo / ComboPerMultiplier, MaxMultiplier);

        public float Accuracy => ShotsFired == 0 ? 0f : (float)ShotsHit / ShotsFired;

        /// <summary>Spends one flash-pellet. Returns false if the player can't shoot right now.</summary>
        public bool TryFire()
        {
            if (!RunActive || Reloading || Ammo <= 0)
                return false;
            Ammo--;
            ShotsFired++;
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
            return true;
        }

        public void StartReload()
        {
            if (!RunActive || Reloading || Ammo == MaxAmmo)
                return;
            StartCoroutine(ReloadRoutine(_runId));
        }

        IEnumerator ReloadRoutine(int run)
        {
            Reloading = true;
            ReloadStateChanged?.Invoke(true);
            // Scaled time, so the reload waits while the game is paused.
            yield return new WaitForSeconds(ReloadTime);
            if (run != _runId || !RunActive)
                yield break;
            Reloading = false;
            Ammo = MaxAmmo;
            ReloadStateChanged?.Invoke(false);
            AmmoChanged?.Invoke(Ammo, MaxAmmo);
        }

        /// <summary>A shot that hit nothing.</summary>
        public void RegisterMiss()
        {
            if (RunActive)
                BreakCombo();
        }

        /// <summary>A predator or hazard was tagged.</summary>
        public void RegisterTag(int points)
        {
            if (!RunActive)
                return;
            ShotsHit++;
            AddCombo();
            AddScore(points * Multiplier);
        }

        public void RegisterHyraxSpawned()
        {
            if (RunActive)
                HyraxesSpawned++;
        }

        public void RegisterHyraxSaved()
        {
            if (!RunActive)
                return;
            HyraxesSaved++;
            AddCombo();
            AddScore(SavePoints * Multiplier);
        }

        /// <summary>The player shot a hyrax and scared it off.</summary>
        public void RegisterHyraxSpooked()
        {
            if (!RunActive)
                return;
            BreakCombo();
            AddScore(-SpookPenalty);
        }

        public void RegisterHyraxCaptured()
        {
            if (!RunActive)
                return;
            HyraxesCaptured++;
            BreakCombo();
            if (HyraxesCaptured % CapturesPerLife == 0)
                LoseLife();
        }

        /// <summary>A rushing predator reached the screen.</summary>
        public void TakeDamage()
        {
            if (!RunActive)
                return;
            BreakCombo();
            Damaged?.Invoke();
            LoseLife();
        }

        public void NotifyRush()
        {
            if (RunActive)
                RushStarted?.Invoke();
        }

        public void EndRun(bool cleared)
        {
            if (!RunActive)
                return;
            RunActive = false;
            float accuracy = Accuracy;
            int accuracyBonus = Mathf.RoundToInt(accuracy * AccuracyBonus);
            int comboBonus = MaxComboReached * ComboBonus;
            int saveBonus = HyraxesSaved * SaveBonus;
            int finalScore = Score + accuracyBonus + comboBonus + saveBonus;
            int rank = HighScores.Submit(Stage.id, finalScore);
            RunEnded?.Invoke(new RunResults
            {
                stageName = Stage.displayName,
                cleared = cleared,
                score = Score,
                accuracy = accuracy,
                accuracyBonus = accuracyBonus,
                maxCombo = MaxComboReached,
                comboBonus = comboBonus,
                saved = HyraxesSaved,
                spawned = HyraxesSpawned,
                saveBonus = saveBonus,
                finalScore = finalScore,
                rank = rank,
                best = HighScores.GetBest(Stage.id),
            });
        }

        void AddScore(int amount)
        {
            Score = Mathf.Max(Score + amount, 0);
            ScoreChanged?.Invoke(Score);
        }

        void AddCombo()
        {
            Combo++;
            MaxComboReached = Mathf.Max(MaxComboReached, Combo);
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
            Lives = Mathf.Max(Lives - 1, 0);
            LivesChanged?.Invoke(Lives);
            if (Lives == 0)
                EndRun(false);
        }
    }
}
