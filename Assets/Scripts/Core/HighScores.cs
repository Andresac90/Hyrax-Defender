using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Local high-score board, stored per stage in a JSON file under
    /// Application.persistentDataPath. (Godot: autoload "HighScores", user://highscores.cfg)
    /// </summary>
    public static class HighScores
    {
        public const int MaxEntries = 5;
        const string FileName = "highscores.json";

        [Serializable]
        class Board
        {
            public List<StageScores> stages = new List<StageScores>();
        }

        [Serializable]
        class StageScores
        {
            public string stageId;
            public List<int> scores = new List<int>();
        }

        static Board _board;

        static string SavePath => Path.Combine(Application.persistentDataPath, FileName);

        // Enter Play Mode Options keep static fields between plays; start each play fresh.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _board = null;

        public static IReadOnlyList<int> GetScores(string stageId) => Find(stageId)?.scores ?? new List<int>();

        public static int GetBest(string stageId)
        {
            var scores = GetScores(stageId);
            return scores.Count > 0 ? scores[0] : 0;
        }

        /// <summary>Records a score and returns its 0-based rank, or -1 if it didn't make the board.</summary>
        public static int Submit(string stageId, int score)
        {
            var entry = Find(stageId);
            if (entry == null)
            {
                entry = new StageScores { stageId = stageId };
                Load().stages.Add(entry);
            }
            entry.scores.Add(score);
            entry.scores.Sort((a, b) => b.CompareTo(a));
            if (entry.scores.Count > MaxEntries)
                entry.scores.RemoveRange(MaxEntries, entry.scores.Count - MaxEntries);
            Save();
            return entry.scores.IndexOf(score);
        }

        static StageScores Find(string stageId) => Load().stages.Find(s => s.stageId == stageId);

        static Board Load()
        {
            if (_board != null)
                return _board;
            _board = new Board();
            // A missing or unreadable file just means no scores yet.
            try
            {
                if (File.Exists(SavePath))
                    _board = JsonUtility.FromJson<Board>(File.ReadAllText(SavePath)) ?? new Board();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not read high scores: {e.Message}");
            }
            return _board;
        }

        static void Save()
        {
            try
            {
                File.WriteAllText(SavePath, JsonUtility.ToJson(_board, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not save high scores: {e.Message}");
            }
        }
    }
}
