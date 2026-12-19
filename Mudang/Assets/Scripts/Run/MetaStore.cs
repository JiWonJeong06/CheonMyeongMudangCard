using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mudang.Core.Run;
using Mudang.Data;
using UnityEngine;

namespace Mudang.Run
{
    /// <summary>
    /// 판 밖 진행 파일 (이 PC에만: Application.persistentDataPath/meta.json). 영력 · 해금 퀘스트.
    /// 멀티도 각자 자기 PC 기준 (2026-12-19 정지원: 영력은 각자, 내가 조종한 캐릭터만).
    /// </summary>
    public static class MetaStore
    {
        const string FileName = "meta.json";
        const long MaxBytes = 256 * 1024;

        static MetaData data;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static MetaData Data => data ?? (data = Load());

        public static bool IsUnlocked(string id) => Data.IsUnlocked(GameData.Db, id);

        public static event Action Changed;

        /// <summary>이 PC에 저장한 단계 (스탯 · 패시브 · 궁극기).</summary>
        public static Core.Data.ShinLevels Shin(string id) => Data.ShinOf(id);

        /// <summary>한 단계 올리기. 성공하면 null, 아니면 이유.</summary>
        public static string BuyShin(string id, string key)
        {
            var error = Data.BuyShin(GameData.Db, id, key);
            if (error == null) { Save(); Changed?.Invoke(); }
            return error;
        }

        /// <summary>포인트 초기화 (무료).</summary>
        public static void ResetPoints(string id)
        {
            Data.ResetPoints(id);
            Save(); Changed?.Invoke();
        }

        /// <summary>판이 끝난 뒤 영력 받기 (한 판에 한 번). 받았으면 (얻은 점수, 새로 연 캐릭터), 이미 받았으면 null.</summary>
        public static (int score, List<string> unlocked)? AwardRun(RunState run)
        {
            if (run == null) return null;
            var result = Data.ApplyRun(GameData.Db, run.RunId, run.Record, run.Party.Select(m => m.Def.Kind).ToList(), RunSession.ControlsMember);
            if (result != null) { Save(); Changed?.Invoke(); }
            return result;
        }

#if UNITY_EDITOR
        /// <summary>개발자 키 (편집기에서만): 해금한 캐릭터 모두 영력 점수 더하기 · 빼기.</summary>
        public static void DevAddScore(int delta)
        {
            foreach (var info in GameData.Db.HeroInfos)
            {
                if (!IsUnlocked(info.Id)) continue;
                var h = Data.Heroes.FirstOrDefault(x => x.Id == info.Id);
                if (h == null) Data.Heroes.Add(h = new MetaData.HeroSave { Id = info.Id });
                h.Score = (int)Math.Max(0, Math.Min(MetaData.MaxScore, (long)h.Score + delta));
                var (p, q) = Data.Free(GameData.Db, info.Id);
                if (p < 0 || q < 0) h.Levels = new Core.Data.ShinLevels();
            }
            Data.CheckCounters(GameData.Db);
            Save(); Changed?.Invoke();
        }

        /// <summary>개발자 키 (편집기에서만): 영력 · 해금 · 저장한 판을 모두 지움.</summary>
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
                Debug.LogError("[영력] 읽지 못함: " + e.Message);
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
                Debug.LogError("[영력] 저장하지 못함: " + e.Message);
            }
        }
    }
}
