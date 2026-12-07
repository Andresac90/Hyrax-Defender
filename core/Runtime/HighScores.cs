using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HyraxDefender.Core
{
    /// <summary>
    /// Local high-score board: top 5 per stage, saved as a small JSON file. Each engine
    /// passes its own save folder.
    /// </summary>
    public sealed class HighScores
    {
        public const int MaxEntries = 5;
        public const string FileName = "highscores.json";

        readonly string _path;
        readonly Dictionary<string, List<int>> _scores = new Dictionary<string, List<int>>();

        /// <param name="path">File to load and save; null keeps scores in memory only.</param>
        public HighScores(string path)
        {
            _path = path;
            if (path != null && File.Exists(path))
            {
                try { Parse(File.ReadAllText(path)); }
                catch (Exception) { _scores.Clear(); } // A damaged file just means no scores.
            }
        }

        public IReadOnlyList<int> GetScores(string stageId) =>
            _scores.TryGetValue(stageId, out var list) ? list : (IReadOnlyList<int>)Array.Empty<int>();

        public int GetBest(string stageId)
        {
            var scores = GetScores(stageId);
            return scores.Count > 0 ? scores[0] : 0;
        }

        /// <summary>Records a score; returns its 0-based rank, or -1 if it didn't make the board.</summary>
        public int Submit(string stageId, int score)
        {
            var list = new List<int>(GetScores(stageId)) { score };
            list.Sort((a, b) => b.CompareTo(a));
            if (list.Count > MaxEntries)
                list.RemoveRange(MaxEntries, list.Count - MaxEntries);
            _scores[stageId] = list;
            Save();
            return list.IndexOf(score);
        }

        void Save()
        {
            if (_path == null)
                return;
            var json = new StringBuilder("{\n");
            int i = 0;
            foreach (var pair in _scores)
            {
                json.Append("  \"").Append(pair.Key).Append("\": [");
                json.Append(string.Join(", ", pair.Value.ConvertAll(v => v.ToString(CultureInfo.InvariantCulture))));
                json.Append(++i < _scores.Count ? "],\n" : "]\n");
            }
            json.Append("}\n");
            string directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(_path, json.ToString());
        }

        // Reads {"stage": [1, 2, 3], ...}: the only shape this class ever writes.
        void Parse(string json)
        {
            int i = 0;
            while (true)
            {
                int keyStart = json.IndexOf('"', i);
                if (keyStart < 0)
                    return;
                int keyEnd = json.IndexOf('"', keyStart + 1);
                int open = json.IndexOf('[', keyEnd);
                int close = json.IndexOf(']', open);
                string key = json.Substring(keyStart + 1, keyEnd - keyStart - 1);
                var list = new List<int>();
                foreach (string part in json.Substring(open + 1, close - open - 1).Split(','))
                    if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                        list.Add(value);
                list.Sort((a, b) => b.CompareTo(a));
                _scores[key] = list;
                i = close + 1;
            }
        }
    }
}
