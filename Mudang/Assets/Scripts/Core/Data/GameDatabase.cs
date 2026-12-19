using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>CSV 표들를 읽어 만든 게임 데이터 묶음.</summary>
    public sealed class GameDatabase
    {
        public readonly Dictionary<string, CharacterDef> Characters = new Dictionary<string, CharacterDef>();
        public readonly Dictionary<string, CardDef> Cards = new Dictionary<string, CardDef>();
        public readonly Dictionary<string, EnemyDef> Enemies = new Dictionary<string, EnemyDef>();

        /// <summary>적 아이디 → 행동 목록 (단계 · 순서대로 정렬).</summary>
        public readonly Dictionary<string, List<EnemyActionDef>> EnemyActions = new Dictionary<string, List<EnemyActionDef>>();

        /// <summary>강화한 카드 (아이디 = 원래아이디+A 또는 +B). Cards에는 없음.</summary>
        public readonly Dictionary<string, CardDef> UpgradedCards = new Dictionary<string, CardDef>();

        /// <summary>원래 카드 아이디 → 고를 수 있는 강화 (A · B 중 데모에 있는 것).</summary>
        public readonly Dictionary<string, List<CardDef>> Upgrades = new Dictionary<string, List<CardDef>>();

        /// <summary>원래 카드 · 강화한 카드 모두에서 찾기.</summary>
        public CardDef GetCard(string id) =>
            Cards.TryGetValue(id, out var c) ? c : UpgradedCards.TryGetValue(id, out var u) ? u : UltCards.TryGetValue(id, out var x) ? x : null;

        /// <summary>궁극기 카드 (아이디 = ult_캐릭터_단계). 보상 · 상점에 나오지 않게 Cards와 따로 둔다.</summary>
        public readonly Dictionary<string, CardDef> UltCards = new Dictionary<string, CardDef>();

        /// <summary>장단 소리 (이름, 뽑을 때 붙을 확률 %) · 콤보 목록 (combos.csv).</summary>
        public readonly List<(string name, int weight)> Sounds = new List<(string, int)>();
        public readonly List<ComboDef> Combos = new List<ComboDef>();

        /// <summary>신내림 공통 트리 (shinnaerim.csv 순서).</summary>
        public readonly List<ShinNode> ShinNodes = new List<ShinNode>();

        /// <summary>신내림 공통 칸의 값 (없는 칸 · 0단계 = 0).</summary>
        public int ShinValue(ShinLevels s, string key)
        {
            if (s == null) return 0;
            var n = ShinNodes.Find(x => x.Key == key);
            return n == null ? 0 : n.Value(s.Get(key));
        }

        /// <summary>다음 단계에 드는 영력 포인트 (패시브 · 궁극기는 영력 포인트+). 최대면 null, 비어 있어도 null.</summary>
        public int? ShinPrice(string key, int currentLevel)
        {
            var n = ShinNodes.Find(x => x.Key == key);
            if (n == null || currentLevel >= n.MaxLevel || currentLevel < 0) return null;
            return n.Prices[currentLevel];
        }

        /// <summary>단계를 범위 안으로 (공통 칸 = 그 칸 최대, 패시브 · 궁극기 = 2).</summary>
        public ShinLevels CleanShin(ShinLevels s)
        {
            var c = new ShinLevels();
            if (s == null) return c;
            foreach (var key in ShinLevels.Keys)
            {
                var n = ShinNodes.Find(x => x.Key == key);
                int max = n?.MaxLevel ?? 0;
                c.Set(key, System.Math.Max(0, System.Math.Min(max, s.Get(key))));
            }
            return c;
        }

        /// <summary>패시브 · 궁극기 (SkillDef.Key → 정의).</summary>
        public readonly Dictionary<string, SkillDef> Skills = new Dictionary<string, SkillDef>();

        /// <summary>그 단계가 없으면 낮은 단계로.</summary>
        public SkillDef GetSkill(string characterId, SkillKind kind, int level)
        {
            for (int l = level; l >= 0; l--)
                if (Skills.TryGetValue(SkillDef.Key(characterId, kind, l), out var s)) return s;
            return null;
        }

        /// <summary>원래 장비 (상점 · 보상에 나오는 것). 강화한 장비는 UpgradedEquipment.</summary>
        public readonly Dictionary<string, EquipmentDef> Equipment = new Dictionary<string, EquipmentDef>();

        /// <summary>등급을 올린 장비 (아이디 = 원래아이디+ 또는 ++).</summary>
        public readonly Dictionary<string, EquipmentDef> UpgradedEquipment = new Dictionary<string, EquipmentDef>();

        public EquipmentDef GetEquipment(string id) =>
            id == null ? null : Equipment.TryGetValue(id, out var e) ? e : UpgradedEquipment.TryGetValue(id, out var u) ? u : null;

        /// <summary>캐릭터 소개 · 해금 (character_info.csv). 나올 캐릭터(준비 중)도 들어 있음.</summary>
        public readonly List<HeroInfo> HeroInfos = new List<HeroInfo>();
        public readonly List<EncounterDef> Encounters = new List<EncounterDef>();

        /// <summary>성적(S · A · B · C) → (엽전, 오색천).</summary>
        public readonly Dictionary<string, (int coins, int cloth)> BattleRewards = new Dictionary<string, (int, int)>();

        /// <summary>run_settings.csv: 항목 → 값 (지도 · 보상 「임시」 수치).</summary>
        public readonly Dictionary<string, string> Settings = new Dictionary<string, string>();

        public int Setting(string key, int fallback)
        {
            return Settings.TryGetValue(key, out var s) && int.TryParse(s, out var v) ? v : fallback;
        }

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
