using System;
using System.Collections.Generic;
using Mudang.Core.Data;
using Mudang.Core.Run;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    /// <summary>
    /// 카드 상점 · 장비 상점 화면 (지도 씬 안의 덮개). 왼쪽 = 파는 물건, 오른쪽 = 덱 · 장비.
    /// 멀티: 각자 자기 캐릭터 것만 사고팔기 · 강화 (공용 옥구슬 · 오색천은 먼저 쓰는 사람이), 나가기는 투표.
    /// </summary>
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
        readonly List<ShopItemView> views = new List<ShopItemView>();
        TMP_Text leaveLabel;

        void Awake()
        {
            leaveButton.onClick.AddListener(() => RunSession.Do(RunCommand.VoteLeaveShop()));
            leaveLabel = leaveButton.GetComponentInChildren<TMP_Text>();
        }

        void OnEnable() => RunSession.Message += Result;
        void OnDisable() => RunSession.Message -= Result;

        /// <summary>열기 · 다시 그리기 (판이 바뀔 때마다 불림).</summary>
        public void Open(RunState run)
        {
            bool first = !gameObject.activeSelf;
            this.run = run;
            gameObject.SetActive(true);
            if (first) messageText.text = "";
            bool cards = run.Shop.IsCardShop;
            titleText.text = cards
                ? Texts.T("shop.01", run.UpgradePrice)
                : Texts.T("shop.02");
            deckList.Bind(run, cards ? DeckListMode.CardShop : DeckListMode.EquipShop);
            Refresh();
        }

        void Refresh()
        {
            moneyText.text = Texts.T("map.04", run.Jade, run.Cloth, run.Coins);
            var votes = RunSession.Coop.LeaveVotes;
            leaveLabel.text = RunSession.IsMulti
                ? (votes.Contains(RunSession.LocalPlayer) ? Texts.T("shop.03") : Texts.T("shop.04")) + RunSession.CountText(votes)
                : Texts.T("shop.04");
            var items = run.Shop.Items;
            while (views.Count < items.Count) views.Add(Instantiate(itemPrefab, itemsArea));
            for (int i = 0; i < views.Count; i++)
            {
                bool on = i < items.Count;
                views[i].gameObject.SetActive(on);
                if (!on) continue;
                int idx = i;
                if (run.Shop.IsCardShop)
                {
                    bool mine = RunSession.ControlsMember(items[i].MemberIndex);
                    var buy = mine ? new[] { (Texts.T("shop.05"), (Action)(() => RunSession.Do(RunCommand.BuyCard(idx)))) } : new (string, Action)[0];
                    views[i].Bind(run, items[i], Texts.T("shop.06"), buy);
                }
                else
                {
                    var buyers = new List<(string, Action)>();
                    for (int p = 0; p < run.Party.Count; p++)
                    {
                        if (!RunSession.ControlsMember(p)) continue;
                        int who = p;
                        var slot = items[i].Equipment.Slot;
                        string swap = run.Party[p].Equipment.TryGetValue(slot, out var old) ? $" (← {old.Name})" : "";
                        buyers.Add(($"{run.Party[p].Def.Name}{swap}", () => RunSession.Do(RunCommand.BuyEquipment(idx, who))));
                    }
                    views[i].Bind(run, items[i], Texts.T("shop.07"), buyers.ToArray());
                }
            }
        }

        void Result(string error) => messageText.text = error ?? "";
    }
}
