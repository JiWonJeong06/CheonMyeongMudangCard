using System;
using System.Collections.Generic;
using System.Linq;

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

        /// <summary>읽는 표 이름 (Resources/Data/이름.csv).</summary>
        public static readonly string[] Files =
        {
            "characters", "cards", "enemies", "starter_decks", "enemy_actions",
            "equipment", "encounters", "battle_rewards", "run_settings", "card_upgrades", "shop_settings", "character_info", "skills", "combos", "shinnaerim",
        };

        /// <summary>read(표 이름) → CSV 글.</summary>
        public static Result Load(System.Func<string, string> read)
        {
            var r = new Result { Database = new GameDatabase() };
            LoadCharacters(read("characters"), r);
            LoadCards(read("cards"), r);
            LoadEnemies(read("enemies"), r);
            LoadStarterDecks(read("starter_decks"), r);
            LoadEnemyActions(read("enemy_actions"), r);
            LoadEquipment(read("equipment"), r);
            LoadEncounters(read("encounters"), r);
            LoadBattleRewards(read("battle_rewards"), r);
            LoadSettings(read("run_settings"), r);
            LoadSettings(read("shop_settings"), r);
            LoadUpgrades(read("card_upgrades"), r);
            LoadCharacterInfo(read("character_info"), r);
            LoadSkills(read("skills"), r);
            LoadCombos(read("combos"), r);
            LoadShin(read("shinnaerim"), r);
            return r;
        }

        static void LoadCharacterInfo(string text, Result r)
        {
            var db = r.Database;
            var ids = new HashSet<string>();
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"character_info.csv {row.LineNumber}번째 줄 ({row["아이디"]})";
                var c = new HeroInfo
                {
                    Id = row["아이디"], Name = row["이름"], Title = row["별칭"], Profile = row["정보"],
                    Quote = row["대사"], Story = row["소개"], Play = row["전투"],
                };
                if (!ids.Add(c.Id)) r.Errors.Add($"{at}: 아이디가 겹침");
                c.Group = row["소속"];
                if (System.Array.IndexOf(HeroInfo.Groups, c.Group) < 0) r.Errors.Add($"{at}: 소속은 천명 / 호연파 / 지명 / 인명 중 하나");
                if (!Korean.TryRole(row["직업군"], out c.Role)) r.Errors.Add($"{at}: 직업군 「{row["직업군"]}」을 모름");
                var kind = row["공격유형"].Trim();
                if (kind != "")
                {
                    if (Korean.TryKind(kind, out var k)) c.Kind = k;
                    else r.Errors.Add($"{at}: 공격유형 「{kind}」을 모름 (물리 / 마법 / 빈칸)");
                }
                var price = row["해금"].Trim();
                if (price == "기본") c.Price = 0;
                else if (price == "준비 중") c.Price = -1;
                else if (!int.TryParse(price, out c.Price) || c.Price <= 0) r.Errors.Add($"{at}: 해금은 기본 / 준비 중 / 엽전 값(1 이상)");
                if (db.Characters.TryGetValue(c.Id, out var def))
                {
                    if (c.Upcoming) r.Errors.Add($"{at}: 이미 있는 캐릭터는 준비 중일 수 없음");
                    if (def.Role != c.Role || def.Name != c.Name || c.Kind != def.Kind) r.Errors.Add($"{at}: 이름 · 직업군 · 공격유형이 characters.csv와 다름");
                }
                else if (!c.Upcoming) r.Errors.Add($"{at}: characters.csv에 없는 캐릭터는 「준비 중」이어야 함");
                db.HeroInfos.Add(c);
            }
            foreach (var id in db.Characters.Keys)
                if (!ids.Contains(id)) r.Errors.Add($"character_info.csv: 「{id}」 줄이 없음");
        }

        static void LoadShin(string text, Result r)
        {
            var db = r.Database;
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"shinnaerim.csv {row.LineNumber}번째 줄 ({row["항목"]} {row["단계"]})";
                var key = row["항목"];
                if (Array.IndexOf(ShinLevels.Keys, key) < 0) { r.Errors.Add($"{at}: 항목은 hp · power · speed · energy · resist · block · passive · ult"); continue; }
                var n = db.ShinNodes.Find(x => x.Key == key);
                if (n == null) { n = new ShinNode { Key = key, Name = row["이름"] }; db.ShinNodes.Add(n); }
                int level = Int(row, "단계", at, r);
                if (level != n.Values.Count + 1) { r.Errors.Add($"{at}: 단계는 1부터 차례로"); continue; }
                n.Values.Add(key == "passive" || key == "ult" ? 0 : Int(row, "값", at, r));
                n.Prices.Add(OptionalInt(row, "엽전", at, r));
            }
        }

        static void LoadCombos(string text, Result r)
        {
            var db = r.Database;
            var later = new List<(CsvRow row, string at)>();
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"combos.csv {row.LineNumber}번째 줄 ({row["이름"]})";
                if (row["종류"] == "소리") db.Sounds.Add((row["이름"], Int(row, "값", at, r)));
                else if (row["종류"] == "콤보") later.Add((row, at));
                else r.Errors.Add($"{at}: 종류는 소리 / 콤보");
            }
            if (db.Sounds.Count > 0 && db.Sounds.Sum(s => s.weight) != 100) r.Errors.Add("combos.csv: 소리 확률의 합이 100이 아님");
            foreach (var (row, at) in later)
            {
                var names = row["값"].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var beats = names.Select(n => db.Sounds.FindIndex(s => s.name == n)).ToArray();
                if (beats.Length < 2 || beats.Any(b => b < 0)) { r.Errors.Add($"{at}: 소리 「{row["값"]}」를 모름 (소리 줄에 있는 이름을 띄어 써야 함)"); continue; }
                db.Combos.Add(new ComboDef { Name = row["이름"], Beats = beats });
            }
        }

        static void LoadSkills(string text, Result r)
        {
            var db = r.Database;
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"skills.csv {row.LineNumber}번째 줄 ({row["캐릭터"]} {row["종류"]} {row["단계"]})";
                var s = new SkillDef
                {
                    CharacterId = row["캐릭터"], Name = row["기술이름"], Text = row["글"], Change = row["바뀐점"], Memo = row["메모"],
                    Level = Int(row, "단계", at, r),
                };
                if (!db.HeroInfos.Exists(h => h.Id == s.CharacterId)) r.Errors.Add($"{at}: character_info에 없는 캐릭터");
                if (row["종류"] == "패시브") s.Kind = SkillKind.Passive;
                else if (row["종류"] == "궁극기") s.Kind = SkillKind.Ultimate;
                else r.Errors.Add($"{at}: 종류는 패시브 / 궁극기");
                if (s.Level < 0 || s.Level > 2) r.Errors.Add($"{at}: 단계는 0 · 1 · 2");

                foreach (var part in row["값"].Split(';'))
                {
                    var kv = part.Trim();
                    if (kv.Length == 0) continue;
                    var bits = kv.Split('=');
                    if (bits.Length != 2 || !int.TryParse(bits[1].Trim(), out var v)) { r.Errors.Add($"{at}: 값 「{kv}」은 이름=숫자"); continue; }
                    s.Params[bits[0].Trim()] = v;
                }

                if (s.Kind == SkillKind.Ultimate)
                {
                    s.GaugeMax = Int(row, "게이지", at, r);
                    var card = new CardDef
                    {
                        Id = $"ult_{s.CharacterId}_{s.Level}", Name = s.Name, Text = s.Text, Memo = s.Memo,
                        Owner = row["캐릭터이름"], OwnerCharacterId = s.CharacterId,
                        Cost = 0, Exhaust = true, Rarity = Rarity.Legendary, Status = DesignStatus.Confirmed,
                        EffectScriptText = row["효과식"], IsUltimate = true,
                    };
                    if (!Korean.TryTarget(row["대상"], out card.Target)) r.Errors.Add($"{at}: 대상 「{row["대상"]}」을 모름");
                    card.Effects = EffectScript.Parse(card.EffectScriptText, null, null, r.Errors, at);
                    card.Type = card.Effects.Exists(e => e.Op.StartsWith("dmg")) ? CardType.Attack : CardType.Skill;
                    s.Card = card;
                    AddUnique(db.UltCards, card.Id, card, at, r);
                }
                AddUnique(db.Skills, SkillDef.Key(s.CharacterId, s.Kind, s.Level), s, at, r);
            }
        }

        static void LoadCharacters(string text, Result r)
        {
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"characters.csv {row.LineNumber}번째 줄";
                var c = new CharacterDef { Id = row["아이디"], Name = row["이름"], Memo = row["메모"], Description = row["설명"] };
                if (!Korean.TryRole(row["직업군"], out c.Role)) r.Errors.Add($"{at}: 직업군 「{row["직업군"]}」을 모름");
                if (!Korean.TryKind(row["공격유형"], out c.Kind)) r.Errors.Add($"{at}: 공격유형 「{row["공격유형"]}」을 모름");
                if (!Korean.TryRange(row["사거리"], out c.Range)) r.Errors.Add($"{at}: 사거리 「{row["사거리"]}」를 모름 (근거리 / 원거리)");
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
                if (!Korean.TryRole(row["직업군"], out e.Class)) r.Errors.Add($"{at}: 직업군 「{row["직업군"]}」을 모름 (수호 / 공격 / 지원)");
                if (!Korean.TryTier(row["등급"], out e.Tier)) r.Errors.Add($"{at}: 등급 「{row["등급"]}」을 모름");
                e.MaxHp = Int(row, "체력", at, r);
                e.Speed = Int(row, "속도", at, r);
                e.Resist = Resist(row, at, r);
                if (!Korean.TryRow(row["줄"], out e.Row)) r.Errors.Add($"{at}: 줄 「{row["줄"]}」을 모름 (앞 / 뒤)");
                var aim = row["노림"].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (aim.Length == 2 && int.TryParse(aim[1], out var aimP) && aimP >= 0 && aimP <= 100
                    && (aim[0] == "앞" || aim[0] == "뒤" || aim[0] == "약함"))
                {
                    e.Aim = aim[0] == "앞" ? EnemyTarget.Front : aim[0] == "뒤" ? EnemyTarget.Back : EnemyTarget.LowestHp;
                    e.AimPercent = aimP;
                }
                else if (aim.Length != 0) r.Errors.Add($"{at}: 노림 「{row["노림"]}」을 모름 (비우거나 「앞 60」 · 「뒤 60」 · 「약함 60」)");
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
                else if (ownerChar != null && card.OwnerCharacterId != ownerChar.Id
                         && !(card.OwnerCharacterId == null && card.OwnerRole == ownerChar.Role)) // 캐릭터 줄에는 자기 고유 + 자기 직업군 공통 카드
                    r.Errors.Add($"{at}: 카드 「{cardId}」는 {owner}의 고유 카드도 {Korean.Name(ownerChar.Role)} 공통 카드도 아님");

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
                a.Cost = row["비용"].Length == 0 ? 1 : Int(row, "비용", at, r);
                a.Copies = row["장수"].Length == 0 ? 2 : Int(row, "장수", at, r);
                if (a.Cost < 0 || a.Cost > 10) r.Errors.Add($"{at}: 비용은 0~10");
                if (a.Copies < 0) r.Errors.Add($"{at}: 장수는 0 이상");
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

        static void LoadEquipment(string text, Result r)
        {
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"equipment.csv {row.LineNumber}번째 줄 ({row["아이디"]})";
                var e = new EquipmentDef { Id = row["아이디"], Name = row["이름"], Text = row["효과문"], Memo = row["메모"], EffectScriptText = row["효과식"] };
                if (!Korean.TrySlot(row["종류"], out e.Slot)) r.Errors.Add($"{at}: 종류 「{row["종류"]}」를 모름 (무기 / 방어구 / 장신구 / 부적)");
                if (!Korean.TryRarity(row["등급"], out e.Grade) || e.Grade > Rarity.Epic) r.Errors.Add($"{at}: 등급은 일반 / 희귀 / 영웅 중 하나");
                e.N = OptionalInt(row, "N", at, r);
                e.M = OptionalInt(row, "M", at, r);
                e.Effects = EffectScript.Parse(e.EffectScriptText, e.N, e.M, r.Errors, at, EffectScript.EquipOps);
                e.BaseId = e.Id;
                AddUnique(r.Database.Equipment, e.Id, e, at, r);
                // 등급 올리기 (2026-12-14 정지원): 일반 → 희귀 → 영웅, 수치는 그 등급 칸 값 (오색천)
                var cur = e;
                foreach (var (g, col) in new[] { (Rarity.Rare, "희귀"), (Rarity.Epic, "영웅") })
                {
                    if (cur.Grade >= g) continue;
                    var n = OptionalInt(row, col + "N", at, r);
                    if (n == null) break;
                    var m = OptionalInt(row, col + "M", at, r) ?? cur.M;
                    var u = new EquipmentDef
                    {
                        Id = cur.Id + "+", Name = cur.Name.TrimEnd('+') + new string('+', cur.Id.Length - e.Id.Length + 1),
                        Text = e.Text, Memo = e.Memo, EffectScriptText = e.EffectScriptText, Slot = e.Slot, Grade = g,
                        N = n, M = m, BaseId = e.Id,
                    };
                    u.Effects = EffectScript.Parse(u.EffectScriptText, u.N, u.M, r.Errors, at, EffectScript.EquipOps);
                    r.Database.UpgradedEquipment[u.Id] = u;
                    cur.Next = u;
                    cur = u;
                }
            }
        }

        static void LoadEncounters(string text, Result r)
        {
            var ids = new HashSet<string>();
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"encounters.csv {row.LineNumber}번째 줄 ({row["아이디"]})";
                var e = new EncounterDef { Id = row["아이디"], Memo = row["메모"] };
                if (!ids.Add(e.Id)) r.Errors.Add($"{at}: 아이디가 겹침");
                if (!Korean.TryNodeType(row["종류"], out e.Kind) || (e.Kind != NodeType.Battle && e.Kind != NodeType.Elite && e.Kind != NodeType.Boss))
                    r.Errors.Add($"{at}: 종류는 일반 / 엘리트 / 보스 중 하나");
                e.MinFloor = Int(row, "층_최소", at, r);
                e.MaxFloor = Int(row, "층_최대", at, r);
                e.Weight = Int(row, "가중치", at, r);
                foreach (var id in row["적"].Split('|'))
                {
                    var t = id.Trim();
                    if (!r.Database.Enemies.ContainsKey(t)) r.Errors.Add($"{at}: 적 「{t}」가 enemies.csv에 없음");
                    e.EnemyIds.Add(t);
                }
                if (e.EnemyIds.Count < 1 || e.EnemyIds.Count > 4) r.Errors.Add($"{at}: 적은 1~4마리");
                r.Database.Encounters.Add(e);
            }
        }

        static void LoadBattleRewards(string text, Result r)
        {
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var at = $"battle_rewards.csv {row.LineNumber}번째 줄";
                r.Database.BattleRewards[row["성적"]] = (Int(row, "옥구슬", at, r), Int(row, "오색천", at, r), Int(row, "엽전", at, r));
            }
            foreach (var g in new[] { "S", "A", "B", "C" })
                if (!r.Database.BattleRewards.ContainsKey(g)) r.Errors.Add($"battle_rewards.csv: 성적 {g} 줄이 없음");
        }

        static void LoadUpgrades(string text, Result r)
        {
            var db = r.Database;
            foreach (var row in Csv.ParseWithHeader(text))
            {
                var baseId = row["카드아이디"];
                var path = row["갈래"];
                var at = $"card_upgrades.csv {row.LineNumber}번째 줄 ({baseId} {path})";
                if (!db.Cards.TryGetValue(baseId, out var b)) { r.Errors.Add($"{at}: 카드 「{baseId}」가 cards.csv에 없음"); continue; }
                if (b.OwnerRole == null) { r.Errors.Add($"{at}: 고유 카드는 강화 없음 (직업군 공통 카드만)"); continue; }
                if (path != "A" && path != "B") { r.Errors.Add($"{at}: 갈래는 A / B"); continue; }
                var c = new CardDef
                {
                    Id = baseId + "+" + path, Name = b.Name + "+", Owner = b.Owner, OwnerRole = b.OwnerRole,
                    Type = b.Type, Rarity = b.Rarity, Status = b.Status, Text = row["효과문"], Memo = row["메모"],
                    EffectScriptText = row["효과식"], BaseId = baseId, UpgradePath = path,
                };
                c.Cost = Int(row, "비용", at, r);
                if (!Korean.TryTarget(row["대상"], out c.Target)) r.Errors.Add($"{at}: 대상 「{row["대상"]}」을 모름");
                c.N = OptionalInt(row, "N", at, r);
                c.M = OptionalInt(row, "M", at, r);
                c.Effects = EffectScript.Parse(c.EffectScriptText, c.N, c.M, r.Errors, at);
                c.Exhaust = YesNo(row, "소멸", at, r);
                if (db.UpgradedCards.ContainsKey(c.Id)) { r.Errors.Add($"{at}: 겹침"); continue; }
                db.UpgradedCards[c.Id] = c;
                if (!db.Upgrades.TryGetValue(baseId, out var list)) db.Upgrades[baseId] = list = new List<CardDef>();
                list.Add(c);
            }
        }

        static void LoadSettings(string text, Result r)
        {
            foreach (var row in Csv.ParseWithHeader(text)) r.Database.Settings[row["항목"]] = row["값"];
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
