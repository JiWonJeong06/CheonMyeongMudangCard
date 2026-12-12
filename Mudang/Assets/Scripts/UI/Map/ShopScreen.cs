using System;
using System.Collections.Generic;
using Mudang.Core.Data;
using Mudang.Core.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    /// <summary>카드 상점 · 장비 상점 화면 (지도 씬 안의 덮개). 왼쪽 = 파는 물건, 오른쪽 = 내 덱 · 장비.</summary>
    public class ShopScreen : MonoBehaviour
    {
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text moneyText;
        [SerializeField] TMP_Text messageText;
        [SerializeField] RectTransform itemsArea;
        [SerializeField] ShopItemView itemPrefab;
        [SerializeField] DeckList deckList;
        [SerializeField] Button leaveButton;

        RunState run;
        Action onLeave;
        readonly List<ShopItemView> views = new List<ShopItemView>();

        void Awake() => leaveButton.onClick.AddListener(() => onLeave?.Invoke());

        public void Open(RunState run, Action leave)
        {
            this.run = run;
            onLeave = leave;
            gameObject.SetActive(true);
            messageText.text = "";
            bool cards = run.Shop.IsCardShop;
            titleText.text = cards
                ? $"카드 상점 — 사기 · 팔기 · 강화 (직업군 공통 카드만, 강화 {run.UpgradePrice})"
                : "장비 상점 — 사기 · 팔기 (같은 종류는 교체)";
            deckList.Bind(run, cards ? DeckListMode.CardShop : DeckListMode.EquipShop, Result);
            Refresh();
        }

        void Refresh()
        {
            moneyText.text = $"돈 {run.Gold}   옥구슬 {run.Jade}";
            var items = run.Shop.Items;
            while (views.Count < items.Count) views.Add(Instantiate(itemPrefab, itemsArea));
            for (int i = 0; i < views.Count; i++)
            {
                bool on = i < items.Count;
                views[i].gameObject.SetActive(on);
                if (!on) continue;
                int idx = i;
                if (run.Shop.IsCardShop)
                    views[i].Bind(run, items[i], "돈", ("사기", () => Result(run.BuyCard(idx))));
                else
                {
                    var buyers = new (string, Action)[run.Party.Count];
                    for (int p = 0; p < run.Party.Count; p++)
                    {
                        int who = p;
                        var slot = items[i].Equipment.Slot;
                        string swap = run.Party[p].Equipment.TryGetValue(slot, out var old) ? $" (← {old.Name})" : "";
                        buyers[p] = ($"{run.Party[p].Def.Name}{swap}", () => Result(run.BuyEquipment(idx, who)));
                    }
                    views[i].Bind(run, items[i], "옥구슬", buyers);
                }
            }
        }

        void Result(string error)
        {
            messageText.text = error ?? "";
            deckList.Refresh();
            Refresh();
        }
    }
}
