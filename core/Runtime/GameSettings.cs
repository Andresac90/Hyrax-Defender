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
                    "music={0:0.00}\nsfx={1:0.00}\nshake={2}\n", MusicVolume, SfxVolume, ScreenShake ? 1 : 0));
                _loadedStamp = File.GetLastWriteTimeUtc(FilePath);
            }
            catch (Exception) { }
            Changed?.Invoke();
        }

        /// <summary>Converts a 0..1 slider value to decibels for an audio bus.</summary>
        public static float ToDecibels(float volume) => volume <= 0.001f ? -80f : 20f * MathF.Log10(volume);
    }
}
