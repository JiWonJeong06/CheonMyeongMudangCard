using Mudang.Core.Data;
using UnityEngine;

namespace Mudang.Data
{
    /// <summary>
    /// Unity 쪽 입구: Assets/Resources/Data/*.csv 를 읽어 GameDatabase를 한 번 만들어 둔다.
    /// 잘못 적힌 칸이 있으면 Console에 빨간 줄로 모두 보여 준다.
    /// </summary>
    public static class GameData
    {
        static GameDatabase db;

        public static GameDatabase Db => db ?? (db = Load());

        /// <summary>CSV를 고친 뒤 플레이 중에 다시 읽고 싶을 때.</summary>
        public static void Reload() => db = Load();

        static GameDatabase Load()
        {
            var result = GameDataLoader.Load(
                Read("characters"), Read("cards"), Read("enemies"), Read("starter_decks"), Read("enemy_actions"));
            foreach (var e in result.Errors) Debug.LogError("[데이터] " + e);
            Debug.Log($"[데이터] 캐릭터 {result.Database.Characters.Count} · 카드 {result.Database.Cards.Count} · 적 {result.Database.Enemies.Count} · 적 행동 {CountActions(result.Database)} 읽음 (오류 {result.Errors.Count})");
            return result.Database;
        }

        static int CountActions(GameDatabase d)
        {
            int n = 0;
            foreach (var list in d.EnemyActions.Values) n += list.Count;
            return n;
        }

        static string Read(string name)
        {
            var asset = Resources.Load<TextAsset>("Data/" + name);
            if (asset == null) { Debug.LogError($"[데이터] Resources/Data/{name}.csv 가 없음"); return ""; }
            return asset.text;
        }
    }
}
