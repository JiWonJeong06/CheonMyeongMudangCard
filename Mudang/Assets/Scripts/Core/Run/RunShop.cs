using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Run
{
    /// <summary>상점에 놓인 물건 하나.</summary>
    public sealed class ShopItem
    {
        public CardDef Card;            // 카드 상점: 이 카드를
        public int MemberIndex = -1;    //            이 캐릭터에게 (캐릭터마다 따로 진열)
        public EquipmentDef Equipment;  // 장비 상점: 누구에게 줄지는 살 때 고름
        public int Price;
        public bool Sold;
        public string Name => Card != null ? Card.Name : Equipment.Name;
    }

    public sealed class ShopState
    {
        public NodeType Type;
        public readonly List<ShopItem> Items = new List<ShopItem>();
        public bool IsCardShop => Type == NodeType.CardShop;
    }

    /// <summary>
    /// 카드 상점 (옥구슬): 카드 사기 · 덱에서 팔기 · 직업군 공통 카드 강화.
    /// 장비 상점 (오색천): 장비 사기 · 팔기 · 등급 올리기 (2026-12-14 정지원).
    /// 가격 · 진열 수는 shop_settings.csv (「임시」).
    /// </summary>
    public sealed partial class RunState
    {
        public ShopState Shop { get; private set; }

        void OpenShop(NodeType type)
        {
            Shop = new ShopState { Type = type };
            if (type == NodeType.CardShop)
            {
                int per = Db.Setting("카드_상점_캐릭터당", 2);
                for (int i = 0; i < Party.Count; i++)
                {
                    var pool = CardPool(Party[i]).ToList();
                    Rng.Shuffle(pool);
                    foreach (var c in pool.Take(per))
                        Shop.Items.Add(new ShopItem { Card = c, MemberIndex = i, Price = CardPrice(c) });
                }
            }
            else
            {
                int count = Db.Setting("장비_상점_개수", 4);
                var owned = new HashSet<string>(Party.SelectMany(m => m.Equipment.Values).Select(e => e.BaseId));
                var pool = Db.Equipment.Values.Where(e => !owned.Contains(e.BaseId)).ToList();
                Rng.Shuffle(pool);
                foreach (var e in pool.Take(count).OrderBy(e => e.Slot).ThenBy(e => e.Grade))
                    Shop.Items.Add(new ShopItem { Equipment = e, Price = EquipPrice(e) });
            }
        }

        public int CardPrice(CardDef c) => Db.Setting("카드_구매_" + Korean.Name(c.Rarity), 150);
        public int EquipPrice(EquipmentDef e) => Db.Setting("장비_구매_" + Korean.Name(e.Grade), 150);
        public int CardSellPrice => Db.Setting("카드_판매", 50);
        public int UpgradePrice => Db.Setting("카드_강화", 100);
        public int EquipSellPrice(EquipmentDef e) => EquipPrice(e) * Db.Setting("장비_판매_비율", 50) / 100;
        public int MinDeck => Db.Setting("덱_최소", 5);
        /// <summary>장비 등급 올리기 값 (오색천). 더 못 올리면 0.</summary>
        public int EquipUpgradePrice(EquipmentDef e) => e?.Next == null ? 0 : Db.Setting("장비_강화_" + Korean.Name(e.Next.Grade), 200);

        // ---------- 카드 상점 ----------

        public string BuyCard(int itemIndex)
        {
            if (Shop == null || !Shop.IsCardShop) return L.T("카드 상점이 아님");
            if (itemIndex < 0 || itemIndex >= Shop.Items.Count) return L.T("없는 물건");
            var item = Shop.Items[itemIndex];
            if (item.Sold) return L.T("이미 팔림");
            if (Jade < item.Price) return L.F("옥구슬이 모자람 (필요 {0}, 있음 {1})", item.Price, Jade);
            Jade -= item.Price;
            item.Sold = true;
            Party[item.MemberIndex].Deck.Add(item.Card.Id);
            Log.Add(L.F("{0}: 「{1}」 삼 (옥구슬 -{2})", Party[item.MemberIndex].Def.Name, item.Card.Name, item.Price));
            return null;
        }

        public string SellCard(int memberIndex, int deckIndex)
        {
            if (Shop == null || !Shop.IsCardShop) return L.T("카드 상점이 아님");
            if (!ValidDeckIndex(memberIndex, deckIndex, out var m)) return L.T("없는 카드");
            if (m.Deck.Count <= MinDeck) return L.F("덱은 {0}장보다 적어질 수 없음", MinDeck);
            var name = Db.GetCard(m.Deck[deckIndex]).Name;
            m.Deck.RemoveAt(deckIndex);
            Jade += CardSellPrice;
            Log.Add(L.F("{0}: 「{1}」 팖 (옥구슬 +{2})", m.Def.Name, name, CardSellPrice));
            return null;
        }

        /// <summary>이 카드를 강화할 수 있으면 고를 수 있는 강화 목록, 아니면 빈 목록.</summary>
        public List<CardDef> UpgradeChoices(string cardId) =>
            Db.Upgrades.TryGetValue(cardId, out var list) ? list : new List<CardDef>();

        public string UpgradeCard(int memberIndex, int deckIndex, string path)
        {
            if (Shop == null || !Shop.IsCardShop) return L.T("카드 상점이 아님");
            if (!ValidDeckIndex(memberIndex, deckIndex, out var m)) return L.T("없는 카드");
            var choice = UpgradeChoices(m.Deck[deckIndex]).FirstOrDefault(c => c.UpgradePath == path);
            if (choice == null) return L.T("강화할 수 없는 카드 (고유 카드 · 이미 강화한 카드 · 없는 갈래)");
            if (Jade < UpgradePrice) return L.F("옥구슬이 모자람 (필요 {0}, 있음 {1})", UpgradePrice, Jade);
            Jade -= UpgradePrice;
            m.Deck[deckIndex] = choice.Id;
            Log.Add(L.F("{0}: 「{1}」({2})로 강화 (옥구슬 -{3})", m.Def.Name, choice.Name, path, UpgradePrice));
            return null;
        }

        bool ValidDeckIndex(int memberIndex, int deckIndex, out PartyMember m)
        {
            m = memberIndex >= 0 && memberIndex < Party.Count ? Party[memberIndex] : null;
            return m != null && deckIndex >= 0 && deckIndex < m.Deck.Count;
        }

        // ---------- 장비 상점 ----------

        public string BuyEquipment(int itemIndex, int memberIndex)
        {
            if (Shop == null || Shop.IsCardShop) return L.T("장비 상점이 아님");
            if (itemIndex < 0 || itemIndex >= Shop.Items.Count) return L.T("없는 물건");
            if (memberIndex < 0 || memberIndex >= Party.Count) return L.T("없는 캐릭터");
            var item = Shop.Items[itemIndex];
            if (item.Sold) return L.T("이미 팔림");
            if (Cloth < item.Price) return L.F("오색천이 모자람 (필요 {0}, 있음 {1})", item.Price, Cloth);
            Cloth -= item.Price;
            item.Sold = true;
            Equip(Party[memberIndex], item.Equipment);
            Log.Add(L.F("{0}: 「{1}」 삼 (오색천 -{2})", Party[memberIndex].Def.Name, item.Name, item.Price));
            return null;
        }

        public string SellEquipment(int memberIndex, EquipSlot slot)
        {
            if (Shop == null || Shop.IsCardShop) return L.T("장비 상점이 아님");
            if (memberIndex < 0 || memberIndex >= Party.Count) return L.T("없는 캐릭터");
            var m = Party[memberIndex];
            if (!m.Equipment.TryGetValue(slot, out var e)) return L.T("그 칸에 장비가 없음");
            m.Equipment.Remove(slot);
            m.Hp = Math.Max(1, Math.Min(m.Hp, m.MaxHp));
            int price = EquipSellPrice(e);
            Cloth += price;
            Log.Add(L.F("{0}: 「{1}」 팖 (오색천 +{2})", m.Def.Name, e.Name, price));
            return null;
        }

        /// <summary>낀 장비 등급 올리기 (장비 상점, 오색천).</summary>
        public string UpgradeEquipment(int memberIndex, EquipSlot slot)
        {
            if (Shop == null || Shop.IsCardShop) return L.T("장비 상점이 아님");
            if (memberIndex < 0 || memberIndex >= Party.Count) return L.T("없는 캐릭터");
            var m = Party[memberIndex];
            if (!m.Equipment.TryGetValue(slot, out var e)) return L.T("그 칸에 장비가 없음");
            if (e.Next == null) return L.T("더 올릴 수 없는 장비");
            int price = EquipUpgradePrice(e);
            if (Cloth < price) return L.F("오색천이 모자람 (필요 {0}, 있음 {1})", price, Cloth);
            Cloth -= price;
            Equip(m, e.Next);
            Log.Add(L.F("{0}: 「{1}」({2})로 강화 (오색천 -{3})", m.Def.Name, e.Next.Name, Korean.Name(e.Next.Grade), price));
            return null;
        }

        /// <summary>장비 끼기: 같은 종류는 교체 (원래 것은 사라짐). 최대 체력이 늘면 체력도 그만큼.</summary>
        void Equip(PartyMember m, EquipmentDef e)
        {
            int oldMax = m.MaxHp;
            m.Equipment[e.Slot] = e;
            int diff = m.MaxHp - oldMax;
            m.Hp = Math.Max(1, Math.Min(m.MaxHp, m.Hp + Math.Max(0, diff)));
        }
    }
}
