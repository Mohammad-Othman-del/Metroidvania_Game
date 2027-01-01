using System;
using System.IO;
using UnityEngine;

namespace Metroidvania.World
{
    /// <summary>
    /// Reads and writes the save file (JSON). It writes to a second file first and then swaps them, so a crash while
    /// saving never destroys the old save. A file it can't read is kept next to it as ".broken" and the game starts new.
    /// </summary>
    public static class SaveFile
    {
        /// <summary>The save's path. Tests point it somewhere else.</summary>
        public static string FilePath { get; set; } = Path.Combine(Application.persistentDataPath, "save.json");

        public static bool Exists => File.Exists(FilePath);

        /// <summary>The save, or null if there is none (or it can't be read).</summary>
        public static SaveData Read()
        {
            if (!Exists)
                return null;
            try
            {
                SaveData data = JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath));
                if (data != null && !string.IsNullOrEmpty(data.room))
                    return data;
                throw new FormatException("no room in it");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveFile] Can't read {FilePath} ({e.Message}). Starting a new game; the file is kept as .broken.");
                TryTo(() =>
                {
                    File.Copy(FilePath, FilePath + ".broken", overwrite: true);
                    File.Delete(FilePath);
                });
                return null;
            }
        }

        /// <summary>False if it couldn't be written (disk full, no permission).</summary>
        public static bool Write(SaveData data) => TryTo(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string fresh = FilePath + ".new";
            File.WriteAllText(fresh, JsonUtility.ToJson(data, prettyPrint: true));
            if (Exists)
                File.Replace(fresh, FilePath, null);
            else
                File.Move(fresh, FilePath);
        });

        public static bool Delete() => TryTo(() => File.Delete(FilePath));

        static bool TryTo(Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"[SaveFile] {e.Message}");
                return false;
            }
        }
    }
}
