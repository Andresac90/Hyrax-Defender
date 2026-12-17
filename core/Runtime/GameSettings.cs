using System;
using System.Globalization;
using System.IO;

namespace HyraxDefender.Core
{
    /// <summary>
    /// Player options, saved next to the high scores so both engines share them (change
    /// the music volume in Godot and Unity has it too after a switch).
    /// </summary>
    public static class GameSettings
    {
        public static float MusicVolume = 0.7f;
        public static float SfxVolume = 0.9f;
        public static bool ScreenShake = true;
        /// <summary>Music and sound effects on/off (Options); the volumes stay as set.</summary>
        public static bool MusicOn = true;
        public static bool SfxOn = true;
        /// <summary>1 = solo, 2 = local co-op (two crosshairs, one team).</summary>
        public static int Players = 2;
        /// <summary>Draws the NPC AI (paths, vision cones, hearing, flock links) over the level.</summary>
        public static bool AiDebug = false;
        /// <summary>Highest difficulty unlocked: 0 = Easy only, 1 = Medium, 2 = Hard.</summary>
        public static int Unlocked = 0;

        /// <summary>Music volume after the on/off switch, for the audio bus.</summary>
        public static float EffectiveMusic => MusicOn ? MusicVolume : 0f;
        public static float EffectiveSfx => SfxOn ? SfxVolume : 0f;

        /// <summary>Raised after any change, so views can apply volumes.</summary>
        public static event Action Changed;

        static string FilePath => Path.Combine(EngineSwitch.DataFolder, "settings.txt");
        static DateTime _loadedStamp;

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return;
                _loadedStamp = File.GetLastWriteTimeUtc(FilePath);
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] parts = line.Split('=');
                    if (parts.Length != 2)
                        continue;
                    string key = parts[0].Trim(), value = parts[1].Trim();
                    float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number);
                    switch (key)
                    {
                        case "music": MusicVolume = Math.Clamp(number, 0f, 1f); break;
                        case "sfx": SfxVolume = Math.Clamp(number, 0f, 1f); break;
                        case "shake": ScreenShake = value != "0"; break;
                        case "music_on": MusicOn = value != "0"; break;
                        case "sfx_on": SfxOn = value != "0"; break;
                        case "players": Players = value == "1" ? 1 : 2; break;
                        case "ai_debug": AiDebug = value == "1"; break;
                        case "unlocked": Unlocked = Math.Clamp((int)number, 0, 2); break;
                    }
                }
                Changed?.Invoke();
            }
            catch (Exception)
            {
                // Unreadable settings: keep the defaults.
            }
        }

        /// <summary>Re-reads the file if the other engine saved newer settings.</summary>
        public static void Refresh()
        {
            try
            {
                if (File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) > _loadedStamp)
                    Load();
            }
            catch (Exception) { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(EngineSwitch.DataFolder);
                File.WriteAllText(FilePath, string.Format(CultureInfo.InvariantCulture,
                    "music={0:0.00}\nsfx={1:0.00}\nshake={2}\nmusic_on={3}\nsfx_on={4}\nplayers={5}\nai_debug={6}\nunlocked={7}\n",
                    MusicVolume, SfxVolume, ScreenShake ? 1 : 0, MusicOn ? 1 : 0, SfxOn ? 1 : 0, Players, AiDebug ? 1 : 0, Unlocked));
                _loadedStamp = File.GetLastWriteTimeUtc(FilePath);
            }
            catch (Exception) { }
            Changed?.Invoke();
        }

        /// <summary>Converts a 0..1 slider value to decibels for an audio bus.</summary>
        public static float ToDecibels(float volume) => volume <= 0.001f ? -80f : 20f * MathF.Log10(volume);
    }

    /// <summary>
    /// Level progression: Easy (Canyon) is open from the start; clearing Easy unlocks Medium
    /// (Scrubland), clearing Medium unlocks Hard (Rocky Outcrop). Saved with the settings.
    /// </summary>
    public static class Progression
    {
        public static readonly StageDef[] Order = { Stages.Canyon, Stages.Scrubland, Stages.RockyOutcrop };

        public static int IndexOf(StageDef stage) => Array.IndexOf(Order, stage);

        public static bool IsUnlocked(StageDef stage) => IndexOf(stage) <= GameSettings.Unlocked;

        /// <summary>Records a clear; returns the difficulty it unlocked, or null.</summary>
        public static string RecordClear(StageDef stage)
        {
            int index = IndexOf(stage);
            if (index < 0 || index + 1 >= Order.Length || GameSettings.Unlocked > index)
                return null;
            GameSettings.Unlocked = index + 1;
            GameSettings.Save();
            return Order[index + 1].Difficulty;
        }

        /// <summary>The stage to play next after this one (Play Again keeps the same one).</summary>
        public static StageDef Next(StageDef stage)
        {
            int index = IndexOf(stage);
            return index >= 0 && index + 1 < Order.Length && IsUnlocked(Order[index + 1]) ? Order[index + 1] : stage;
        }
    }
}
