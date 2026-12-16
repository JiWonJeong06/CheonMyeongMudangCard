using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;
using Mudang.Core.Run;
using Mudang.Run;
using Mudang.UI.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    public enum DeckListMode { View, CardShop, EquipShop }

    /// <summary>
    /// 캐릭터 탭 3개 + 그 캐릭터의 장비 · 덱 목록. 덱 보기 · 카드 상점 · 장비 상점에서 같이 쓴다.
    /// 카드 상점: 카드마다 팔기 · 강화 A · 강화 B / 장비 상점: 장비마다 팔기.
    /// </summary>
    public class DeckList : MonoBehaviour
    {
        [SerializeField] Button[] tabs = new Button[3];
        [SerializeField] TMP_Text[] tabLabels = new TMP_Text[3];
        [SerializeField] Color tabOn = new Color(0.85f, 0.65f, 0.3f);
        [SerializeField] Color tabOff = new Color(0.3f, 0.3f, 0.35f);
        [SerializeField] TMP_Text headerText;
        [SerializeField] RectTransform rowsArea;
        [SerializeField] DeckRowView rowPrefab;

        RunState run;
        DeckListMode mode;
        int member;
        readonly List<DeckRowView> rows = new List<DeckRowView>();

        void Awake()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                int k = i;
                tabs[i].onClick.AddListener(() => { member = k; Refresh(); });
            }
        }

        public void Bind(RunState run, DeckListMode mode)
        {
            this.run = run;
            this.mode = mode;
            member = Mathf.Clamp(member, 0, run.Party.Count - 1);
            Refresh();
        }

        public void Refresh()
        {
            if (run == null) return;
            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = i < run.Party.Count;
                tabs[i].gameObject.SetActive(on);
                if (!on) continue;
                tabLabels[i].text = run.Party[i].Def.Name;
                tabs[i].image.color = i == member ? tabOn : tabOff;
            }

            var m = run.Party[member];
            bool mine = RunSession.ControlsMember(member);
            headerText.text = Texts.T("decklist.01", m.Def.Name, m.Hp, m.MaxHp, m.Deck.Count)
                              + (RunSession.IsMulti ? Texts.T("decklist.02", RunSession.SlotOwnerName(m.Slot), (mine ? Texts.T("common.01") : "")) : "");
            int mi = member;

            var lines = new List<(string name, string detail, (string, Action)[] acts)>();
            foreach (EquipSlot slot in Enum.GetValues(typeof(EquipSlot)))
            {
                if (!m.Equipment.TryGetValue(slot, out var e)) { lines.Add((Texts.T("decklist.03", Texts.Tr(Korean.Name(slot))), "", new (string, Action)[0])); continue; }
                var eacts = new List<(string, Action)>();
                if (mode == DeckListMode.EquipShop && mine)
                {
                    eacts.Add((Texts.T("decklist.04", run.EquipSellPrice(e)), () => RunSession.Do(RunCommand.SellEquipment(mi, (int)slot))));
                    if (e.Next != null)
                        eacts.Add((Texts.T("decklist.06", Texts.Tr(Korean.Name(e.Next.Grade)), run.EquipUpgradePrice(e)), () => RunSession.Do(RunCommand.UpgradeEquipment(mi, (int)slot))));
                }
                var acts = eacts.ToArray();
                lines.Add(($"[{Texts.Tr(Korean.Name(slot))}] {e.Name} ({Texts.Tr(Korean.Name(e.Grade))})", Fill(e.Text, e.N, e.M), acts));
            }
            for (int i = 0; i < m.Deck.Count; i++)
            {
                int idx = i;
                var c = run.Db.GetCard(m.Deck[i]);
                var acts = new List<(string, Action)>();
                if (mode == DeckListMode.CardShop && mine)
                {
                    acts.Add((Texts.T("decklist.04", run.CardSellPrice), () => RunSession.Do(RunCommand.SellCard(mi, idx))));
                    foreach (var up in run.UpgradeChoices(c.Id))
                    {
                        int path = up.UpgradePath == "A" ? 0 : 1;
                        acts.Add((Texts.T("decklist.05", up.UpgradePath, run.UpgradePrice), () => RunSession.Do(RunCommand.UpgradeCard(mi, idx, path))));
                    }
                }
                var detail = $"{c.Cost} · {CardView.TypeName(c.Type)} · {CardView.TargetName(c.Target)} — {CardView.FillNumbers(c)}";
                if (mode == DeckListMode.CardShop)
                    foreach (var up in run.UpgradeChoices(c.Id))
                        detail += $"\n  {up.UpgradePath}: {up.Cost} · {CardView.FillNumbers(up)}";
                lines.Add((c.Name, detail, acts.ToArray()));
            }

            while (rows.Count < lines.Count) rows.Add(Instantiate(rowPrefab, rowsArea));
            for (int i = 0; i < rows.Count; i++)
            {
                bool on = i < lines.Count;
                rows[i].gameObject.SetActive(on);
                if (on) rows[i].Set(lines[i].name, lines[i].detail, lines[i].acts);
            }
        }

        public static string Fill(string s, int? n, int? m)
        {
            if (n != null) s = s.Replace("N", n.Value.ToString());
            if (m != null) s = s.Replace("M", m.Value.ToString());
            return s;
        }
    }
}
