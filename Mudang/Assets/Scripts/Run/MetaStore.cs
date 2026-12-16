using System;
using System.IO;
using Mudang.Core.Run;
using Mudang.Data;
using UnityEngine;

namespace Mudang.Run
{
    /// <summary>
    /// 판 밖 진행 파일 (이 PC에만: Application.persistentDataPath/meta.json). 엽전 · 해금.
    /// 멀티도 각자 자기 PC 기준 (2026-12-14 정지원: 각자 자기 해금).
    /// </summary>
    public static class MetaStore
    {
        const string FileName = "meta.json";
        const long MaxBytes = 256 * 1024;

        static MetaData data;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static MetaData Data => data ?? (data = Load());

        public static int Coins => Data.Coins;
        public static bool IsUnlocked(string id) => Data.IsUnlocked(GameData.Db, id);

        public static event Action Changed;

        /// <summary>이 PC에 저장한 신내림 단계.</summary>
        public static Core.Data.ShinLevels Shin(string id) => Data.ShinOf(id);

        /// <summary>신내림 한 단계 올리기. 성공하면 null, 아니면 이유.</summary>
        public static string BuyShin(string id, string key)
        {
            var error = Data.BuyShin(GameData.Db, id, key);
            if (error == null) { Save(); Changed?.Invoke(); }
            return error;
        }

        public static void AwardRun(int runId, int coins)
        {
            if (Data.Award(runId, coins)) { Save(); Changed?.Invoke(); }
        }

        /// <summary>해금. 성공하면 null, 아니면 이유.</summary>
        public static string Unlock(string id)
        {
            var error = Data.Unlock(GameData.Db, id);
            if (error == null) { Save(); Changed?.Invoke(); }
            return error;
        }

#if UNITY_EDITOR
        /// <summary>개발자 키 (편집기에서만): 엽전 더하기 · 빼기 (0 ~ 최대 안으로).</summary>
        public static void DevAddCoins(int delta)
        {
            Data.Coins = (int)Math.Max(0, Math.Min(MetaData.MaxCoins, (long)Data.Coins + delta));
            Save(); Changed?.Invoke();
        }

        /// <summary>개발자 키 (편집기에서만): 엽전 · 해금 · 신내림 · 저장한 판을 모두 지움.</summary>
        public static void DevReset()
        {
            data = new MetaData();
            Save();
            RunSaveStore.Delete();
            Changed?.Invoke();
        }
#endif

        static MetaData Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new MetaData();
                if (new FileInfo(FilePath).Length > MaxBytes) return new MetaData();
                return MetaData.Clean(JsonUtility.FromJson<MetaData>(File.ReadAllText(FilePath)), GameData.Db);
            }
            catch (Exception e)
            {
                Debug.LogError("[엽전] 읽지 못함: " + e.Message);
                return new MetaData();
            }
        }

        static void Save()
        {
            try
            {
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogError("[엽전] 저장하지 못함: " + e.Message);
            }
        }
    }
}
