using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>
    /// CSV 글 5개 → GameDatabase. 잘못 적힌 칸은 멈추지 않고 Errors에 모두 모은다
    /// (엑셀에서 고친 뒤 한 번에 확인할 수 있게).
    /// </summary>
    public static class GameDataLoader
    {
        public sealed class Result
        {
            public GameDatabase Database;
            public List<string> Errors = new List<string>();
            public bool Ok => Errors.Count == 0;
        }

        public static Result Load(string charactersCsv, string cardsCsv, string enemiesCsv, string starterDecksCsv, string enemyActionsCsv)
        {
            var r = new Result { Database = new GameDatabase() };
            LoadCharacters(charactersCsv, r);
            LoadCards(cardsCsv, r);
            LoadEnemies(enemiesCsv, r);
            LoadStarterDecks(starterDecksCsv, r);
            LoadEnemyActions(enemyActionsCsv, r);
            return r;
        }

        static void LoadCharacters(string text, Result r)
        {
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"characters.csv {row.LineNumber}번째 줄";
                var c = new CharacterDef { Id = row["아이디"], Name = row["이름"], Memo = row["메모"] };
                if (!Korean.TryRole(row["직업군"], out c.Role)) r.Errors.Add($"{at}: 직업군 「{row["직업군"]}」을 모름");
                if (!Korean.TryKind(row["공격유형"], out c.Kind)) r.Errors.Add($"{at}: 공격유형 「{row["공격유형"]}」을 모름");
                c.MaxHp = Int(row, "체력", at, r);
                c.Speed = Int(row, "속도", at, r);
                c.EnergyPerTurn = Int(row, "에너지_턴당", at, r);
                c.EnergyMax = Int(row, "에너지_최대", at, r);
                c.HandSize = Int(row, "손패", at, r);
                c.Resist = Resist(row, at, r);
                AddUnique(r.Database.Characters, c.Id, c, at, r);
            }
        }

        static void LoadCards(string text, Result r)
        {
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"cards.csv {row.LineNumber}번째 줄 ({row["아이디"]})";
                var c = new CardDef
                {
                    Id = row["아이디"], Name = row["이름"], Owner = row["소속"], Text = row["효과문"],
                    UpgradeA = row["강화A"], UpgradeB = row["강화B"], Memo = row["메모"],
                    EffectScriptText = row["효과식"],
                };

                if (Korean.TryRole(c.Owner, out var role)) c.OwnerRole = role;
                else
                {
                    var owner = r.Database.FindCharacterByName(c.Owner);
                    if (owner != null) c.OwnerCharacterId = owner.Id;
                    else r.Errors.Add($"{at}: 소속 「{c.Owner}」이 직업군도 캐릭터도 아님");
                }

                c.Cost = Int(row, "비용", at, r);
                if (!Korean.TryCardType(row["종류"], out c.Type)) r.Errors.Add($"{at}: 종류 「{row["종류"]}」를 모름");
                if (!Korean.TryTarget(row["대상"], out c.Target)) r.Errors.Add($"{at}: 대상 「{row["대상"]}」을 모름");
                c.N = OptionalInt(row, "N", at, r);
                c.M = OptionalInt(row, "M", at, r);
                c.Effects = EffectScript.Parse(c.EffectScriptText, c.N, c.M, r.Errors, at);
                c.Exhaust = YesNo(row, "소멸", at, r);
                if (!Korean.TryRarity(row["희귀도"], out c.Rarity)) r.Errors.Add($"{at}: 희귀도 「{row["희귀도"]}」를 모름");
                if (!Korean.TryStatus(row["상태"], out c.Status)) r.Errors.Add($"{at}: 상태 「{row["상태"]}」를 모름 (확정 / 추천안)");
                AddUnique(r.Database.Cards, c.Id, c, at, r);
            }
        }

        static void LoadEnemies(string text, Result r)
        {
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"enemies.csv {row.LineNumber}번째 줄 ({row["아이디"]})";
                var e = new EnemyDef
                {
                    Id = row["아이디"], Name = row["이름"], Group = row["묶음"], Role = row["역할"], Memo = row["메모"],
                };
                if (!Korean.TryTier(row["등급"], out e.Tier)) r.Errors.Add($"{at}: 등급 「{row["등급"]}」을 모름");
                e.MaxHp = Int(row, "체력", at, r);
                e.Speed = Int(row, "속도", at, r);
                e.Resist = Resist(row, at, r);
                if (!Korean.TryRow(row["줄"], out e.Row)) r.Errors.Add($"{at}: 줄 「{row["줄"]}」을 모름 (앞 / 뒤)");
                var art = row["도트"];
                if (art == "있음") e.HasPixelArt = true;
                else if (art != "없음") r.Errors.Add($"{at}: 도트는 있음 / 없음 중 하나");
                AddUnique(r.Database.Enemies, e.Id, e, at, r);
            }
        }

        static void LoadStarterDecks(string text, Result r)
        {
            var db = r.Database;
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"starter_decks.csv {row.LineNumber}번째 줄";
                var owner = row["소속"];
                var cardId = row["카드아이디"];
                var count = Int(row, "장수", at, r);

                bool ownerIsRole = Korean.TryRole(owner, out var role);
                var ownerChar = ownerIsRole ? null : db.FindCharacterByName(owner);
                if (!ownerIsRole && ownerChar == null) r.Errors.Add($"{at}: 소속 「{owner}」이 직업군도 캐릭터도 아님");

                if (!db.Cards.TryGetValue(cardId, out var card)) r.Errors.Add($"{at}: 카드 「{cardId}」가 cards.csv에 없음");
                else if (ownerIsRole && card.OwnerRole != role)
                    r.Errors.Add($"{at}: 카드 「{cardId}」는 {owner} 공통 카드가 아님");
                else if (ownerChar != null && card.OwnerCharacterId != ownerChar.Id)
                    r.Errors.Add($"{at}: 카드 「{cardId}」는 {owner}의 고유 카드가 아님");

                if (!db.StarterEntries.TryGetValue(owner, out var list))
                    db.StarterEntries[owner] = list = new List<(string, int)>();
                list.Add((cardId, count));
            }
        }

        static void LoadEnemyActions(string text, Result r)
        {
            var db = r.Database;
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"enemy_actions.csv {row.LineNumber}번째 줄 ({row["적아이디"]} {row["이름"]})";
                var a = new EnemyActionDef
                {
                    EnemyId = row["적아이디"], Name = row["이름"], Memo = row["메모"], EffectScriptText = row["효과식"],
                };
                if (!db.Enemies.ContainsKey(a.EnemyId)) r.Errors.Add($"{at}: 적 「{a.EnemyId}」가 enemies.csv에 없음");
                a.Phase = row["단계"].Length == 0 ? 0 : Int(row, "단계", at, r);
                a.Order = Int(row, "순서", at, r);
                if (!Korean.TryEnemyTarget(row["대상"], out a.Target))
                    r.Errors.Add($"{at}: 대상 「{row["대상"]}」을 모름 (선두 / 후방 / 무작위 / 전체 / 체력 최저 / 자신 / 동료 전체)");
                if (!Korean.TryRange(row["거리"], out a.Range)) r.Errors.Add($"{at}: 거리 「{row["거리"]}」를 모름 (근거리 / 원거리)");
                if (!Korean.TryKind(row["공격유형"], out a.Kind)) r.Errors.Add($"{at}: 공격유형 「{row["공격유형"]}」을 모름 (물리 / 마법)");
                a.N = OptionalInt(row, "N", at, r);
                a.M = OptionalInt(row, "M", at, r);
                a.Effects = EffectScript.Parse(a.EffectScriptText, a.N, a.M, r.Errors, at, EffectScript.EnemyOps);

                if (!db.EnemyActions.TryGetValue(a.EnemyId, out var list)) db.EnemyActions[a.EnemyId] = list = new List<EnemyActionDef>();
                list.Add(a);
            }
            foreach (var list in db.EnemyActions.Values) list.Sort((x, y) => x.Phase != y.Phase ? x.Phase.CompareTo(y.Phase) : x.Order.CompareTo(y.Order));
            foreach (var e in db.Enemies.Values)
                if (!db.EnemyActions.ContainsKey(e.Id)) r.Errors.Add($"enemy_actions.csv: 적 「{e.Name}」({e.Id})의 행동이 하나도 없음");
        }

        // ---- 칸 읽기 도우미 ----

        static int Int(CsvRow row, string col, string at, Result r)
        {
            if (int.TryParse(row[col], out var v)) return v;
            r.Errors.Add($"{at}: 「{col}」 칸 「{row[col]}」이 숫자가 아님");
            return 0;
        }

        static int? OptionalInt(CsvRow row, string col, string at, Result r)
        {
            var s = row[col];
            if (s.Length == 0) return null;
            if (int.TryParse(s, out var v)) return v;
            r.Errors.Add($"{at}: 「{col}」 칸 「{s}」이 숫자가 아님");
            return null;
        }

        static bool YesNo(CsvRow row, string col, string at, Result r)
        {
            var s = row[col];
            if (s == "O") return true;
            if (s != "X") r.Errors.Add($"{at}: 「{col}」 칸은 O / X 중 하나");
            return false;
        }

        static Resistances Resist(CsvRow row, string at, Result r) => new Resistances(
            Int(row, "저항_근거리물리", at, r), Int(row, "저항_근거리마법", at, r),
            Int(row, "저항_원거리물리", at, r), Int(row, "저항_원거리마법", at, r));

        static void AddUnique<T>(Dictionary<string, T> dict, string id, T value, string at, Result r)
        {
            if (string.IsNullOrEmpty(id)) { r.Errors.Add($"{at}: 아이디가 비어 있음"); return; }
            if (dict.ContainsKey(id)) { r.Errors.Add($"{at}: 아이디 「{id}」가 겹침"); return; }
            dict[id] = value;
        }
    }
}
