using System;
using System.IO;
using Mudang.Core.Data;
using Mudang.Core.Run;
using UnityEngine;

namespace Mudang.Run
{
    /// <summary>
    /// 판 저장 파일 (이 PC에만: Application.persistentDataPath/run_save.json).
    /// 멀티에서는 방장 PC에만 저장한다 (8단계). 나중에 Steam 클라우드.
    /// 쓰기는 임시 파일에 다 쓴 뒤 바꿔 끼워서, 쓰다가 꺼져도 원래 파일이 깨지지 않게 한다.
    /// </summary>
    public static class RunSaveStore
    {
        const string FileName = "run_save.json";
        const long MaxBytes = 2 * 1024 * 1024; // 이보다 큰 파일은 읽지 않음

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static bool Exists => File.Exists(FilePath);

        public static void Save(RunState run)
        {
            if (run == null || !run.CanSave) return;
            try
            {
                var json = JsonUtility.ToJson(run.ToSave(), true);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogError("[저장] 저장하지 못함: " + e.Message);
            }
        }

        /// <summary>저장한 판을 읽음. 없거나 잘못되면 null (잘못된 파일은 지우지 않고 이름을 바꿔 둠).</summary>
        public static RunState Load(GameDatabase db, out string error)
        {
            error = null;
            if (!Exists) return null;
            try
            {
                var info = new FileInfo(FilePath);
                if (info.Length > MaxBytes) { error = Texts.T("runsave.01"); Quarantine(); return null; }
                var data = JsonUtility.FromJson<RunSaveData>(File.ReadAllText(FilePath));
                var run = RunState.FromSave(db, data, out error);
                if (run == null) Quarantine();
                return run;
            }
            catch (Exception e)
            {
                error = Texts.T("runsave.02") + e.Message;
                Quarantine();
                return null;
            }
        }

        public static void Delete()
        {
            try { if (Exists) File.Delete(FilePath); }
            catch (Exception e) { Debug.LogError("[저장] 지우지 못함: " + e.Message); }
        }

        static void Quarantine()
        {
            try
            {
                var bad = FilePath + ".broken";
                if (File.Exists(bad)) File.Delete(bad);
                File.Move(FilePath, bad);
            }
            catch { /* 옮기지 못해도 게임은 새 판으로 진행 */ }
        }
    }
}
