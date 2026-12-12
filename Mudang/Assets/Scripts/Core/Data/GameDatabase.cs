using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>CSV 표 5개를 읽어 만든 게임 데이터 묶음.</summary>
    public sealed class GameDatabase
    {
        public readonly Dictionary<string, CharacterDef> Characters = new Dictionary<string, CharacterDef>();
        public readonly Dictionary<string, CardDef> Cards = new Dictionary<string, CardDef>();
        public readonly Dictionary<string, EnemyDef> Enemies = new Dictionary<string, EnemyDef>();

        /// <summary>적 아이디 → 행동 목록 (단계 · 순서대로 정렬).</summary>
        public readonly Dictionary<string, List<EnemyActionDef>> EnemyActions = new Dictionary<string, List<EnemyActionDef>>();

        /// <summary>소속(직업군 이름 또는 캐릭터 이름) → (카드 아이디, 장수) 목록.</summary>
        public readonly Dictionary<string, List<(string cardId, int count)>> StarterEntries =
            new Dictionary<string, List<(string, int)>>();

        public CharacterDef FindCharacterByName(string name)
        {
            foreach (var c in Characters.Values) if (c.Name == name) return c;
            return null;
        }

        /// <summary>캐릭터의 시작 덱 = 직업군 공통 줄 + 그 캐릭터 줄. 카드 아이디를 장수만큼 늘어놓는다.</summary>
        public List<string> BuildStarterDeck(string characterId)
        {
            var deck = new List<string>();
            if (!Characters.TryGetValue(characterId, out var ch)) return deck;
            Append(deck, Korean.Name(ch.Role));
            Append(deck, ch.Name);
            return deck;
        }

        void Append(List<string> deck, string owner)
        {
            if (!StarterEntries.TryGetValue(owner, out var entries)) return;
            foreach (var (cardId, count) in entries)
                for (int i = 0; i < count; i++) deck.Add(cardId);
        }
    }
}
