using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;
using Mudang.Core.Run;
using Mudang.Data;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    /// <summary>
    /// 지도 화면. 판이 없으면(이 씬에서 바로 Play) Inspector의 파티로 새 판을 만든다.
    /// 칸 배치 간격 · 색은 Inspector와 프리팹에서 고친다.
    /// 멀티: 칸을 누르면 투표 (모두 투표하면 정해짐, 동률이면 방장), 휴식은 모두 준비하면.
    /// </summary>
    public class MapScreen : MonoBehaviour
    {
        [Header("시험 판 설정 (이 씬에서 바로 Play 할 때)")]
        [Tooltip("자리 1 · 2 · 3 = 앞 · 가운데 · 뒤. characters.csv의 아이디")]
        [SerializeField] string[] partyIds = { "park_gyuhyuk", "ha_young", "sim_yeore" };
        [SerializeField] int seed = 1;
        [SerializeField] bool randomSeedEachTime = true;
        [Tooltip("지도 씬에서 바로 Play할 때: 저장한 판이 있으면 이어서")]
        [SerializeField] bool continueSavedRun = true;

        [Header("칸 배치")]
        [SerializeField] RectTransform content;     // ScrollRect 안의 내용
        [SerializeField] RectTransform lineLayer;   // 길(선)이 들어갈 곳 (칸보다 뒤)
        [SerializeField] RectTransform nodeLayer;
        [SerializeField] MapNodeView nodePrefab;
        [SerializeField] Image linePrefab;
        [SerializeField] float floorSpacing = 140f;
        [SerializeField] float laneSpacing = 240f;
        [SerializeField] float margin = 120f;
        [SerializeField] float lineWidth = 6f;
        [SerializeField] Color lineColor = new Color(1, 1, 1, 0.25f);
        [SerializeField] Color pathColor = new Color(1f, 0.85f, 0.4f, 0.9f);
        [SerializeField] ScrollRect scroll;

        [Header("글")]
        [Header("칸 종류 표 (2026-12-16): 아이콘 옆 글은 ui_texts map.legend.*")]
        [SerializeField] TMP_Text legendTitle;
        [SerializeField] TMP_Text[] legendTexts = new TMP_Text[6];   // 일반 · 엘리트 · 보스 · 카드 상점 · 장비 상점 · 휴식

        [SerializeField] TMP_Text moneyText;
        [SerializeField] TMP_Text partyText;
        [SerializeField] TMP_Text messageText;

        [Header("휴식 · 상점 · 덱 보기 · 판 결과")]
        [SerializeField] GameObject restPanel;
        [SerializeField] Button restButton;
        [SerializeField] ShopScreen shopScreen;
        [SerializeField] DeckScreen deckScreen;
        [SerializeField] Button deckButton;
        [SerializeField] GameObject resultPanel;
        [SerializeField] TMP_Text resultText;
        [SerializeField] Button newRunButton;
        [SerializeField] Button titleButton;
        [Tooltip("일시정지 (왼쪽 위 버튼 · Esc)")]
        [SerializeField] PauseMenu pauseMenu;

        RunState run;
        readonly Dictionary<int, MapNodeView> views = new Dictionary<int, MapNodeView>();
        readonly List<(Image line, int from, int to)> lines = new List<(Image, int, int)>();

        void Start()
        {
            if (legendTitle != null) legendTitle.text = Texts.T("map.legend.title");
            for (int i = 0; i < legendTexts.Length; i++) if (legendTexts[i] != null) legendTexts[i].text = Texts.T("map.legend." + i);
            restButton.onClick.AddListener(() => RunSession.Do(RunCommand.Ready()));
            restLabel = restButton.GetComponentInChildren<TMP_Text>();
            deckButton.onClick.AddListener(() => deckScreen.Open(run));
            // 판 결과 → 타이틀로 (저장 파일은 판이 끝날 때 이미 지움)
            newRunButton.onClick.AddListener(() => RunSession.LeaveToTitle());
            // 지도에서 타이틀로: 칸을 고르는 때라 이미 저장돼 있음 → 타이틀의 「이어 하기」로 (멀티면 방에서 나감)
            titleButton.onClick.AddListener(() => RunSession.LeaveToTitle());
            shopScreen.gameObject.SetActive(false);
            deckScreen.gameObject.SetActive(false);
            NewRunIfNeeded();
            // Esc: 덱 보기 → 닫기, 그 밖에는 일시정지 (2026-12-16 정지원)
            BackStack.Push(this, () =>
            {
                if (deckScreen.gameObject.activeSelf) deckScreen.gameObject.SetActive(false);
                else if (pauseMenu != null) pauseMenu.Open();
            });
            RunSession.Changed += OnChanged;
            RunSession.Message += Show;
            if (run == null) { Show(Texts.T("map.01")); return; }
            Build();
            Refresh();
            ScrollToCurrent();
        }

        void OnDestroy()
        {
            RunSession.Changed -= OnChanged;
            RunSession.Message -= Show;
        }

        TMP_Text restLabel;

        void OnChanged()
        {
            if (RunSession.Current == null) return;
            bool rebuild = run == null || run.Map.Nodes.Count != RunSession.Current.Map.Nodes.Count || views.Count == 0;
            run = RunSession.Current;
            if (rebuild) { Build(); ScrollToCurrent(); }
            else foreach (var v in views.Values) v.Rebind(run.Map.Get(v.Node.Id));
            Refresh();
        }

        void NewRunIfNeeded()
        {
            if (RunSession.Current != null) { run = RunSession.Current; return; }
            if (RunSession.IsClient) return; // 손님: 방장이 보낼 때까지 기다림
            RunState start = null;
            if (continueSavedRun && RunSaveStore.Exists)
            {
                start = RunSaveStore.Load(GameData.Db, out var error);
                Show(start != null ? Texts.T("map.02") : Texts.T("map.03") + error);
            }
            start ??= new RunState(GameData.Db, partyIds.Where(id => !string.IsNullOrEmpty(id)).Take(3).ToList(),
                randomSeedEachTime ? Random.Range(1, int.MaxValue) : seed);
            RunSession.StartSolo(start, loadScene: false);
            run = RunSession.Current;
        }

        void Build()
        {
            foreach (var v in views.Values) Destroy(v.gameObject);
            foreach (var l in lines) Destroy(l.line.gameObject);
            views.Clear(); lines.Clear();

            int topFloor = run.Map.Floors + 2;
            content.sizeDelta = new Vector2(content.sizeDelta.x, margin * 2 + floorSpacing * (topFloor - 1));

            foreach (var n in run.Map.Nodes)
            {
                var v = Instantiate(nodePrefab, nodeLayer);
                ((RectTransform)v.transform).anchoredPosition = PositionOf(n);
                v.Bind(n, OnNodeClicked);
                views[n.Id] = v;
            }
            foreach (var n in run.Map.Nodes)
                foreach (var id in n.Next)
                {
                    var line = Instantiate(linePrefab, lineLayer);
                    Stretch((RectTransform)line.transform, PositionOf(n), PositionOf(run.Map.Get(id)));
                    lines.Add((line, n.Id, id));
                }
        }

        /// <summary>1층이 맨 아래, 보스가 맨 위. 같은 층 칸은 가운데 기준으로 나란히.</summary>
        Vector2 PositionOf(MapNode n)
        {
            float x = (n.Index - (n.CountOnFloor - 1) / 2f) * laneSpacing;
            float y = margin + (n.Floor - 1) * floorSpacing;
            return new Vector2(x, y);
        }

        void Stretch(RectTransform rt, Vector2 a, Vector2 b)
        {
            var d = b - a;
            rt.anchoredPosition = (a + b) / 2f;
            rt.sizeDelta = new Vector2(d.magnitude, lineWidth);
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        void Refresh()
        {
            var choices = new HashSet<int>(run.Choices().Select(n => n.Id));
            var visited = new HashSet<int>(run.Visited);
            var coop = RunSession.Coop;
            foreach (var v in views.Values)
            {
                v.Refresh(choices.Contains(v.Node.Id), run.Current != null && run.Current.Id == v.Node.Id, visited.Contains(v.Node.Id));
                // 투표 표시: 누가 이 칸에 투표했는지
                var who = Enumerable.Range(0, coop.VoteNodes.Count).Where(i => coop.VoteNodes[i] == v.Node.Id)
                    .Select(i => RunSession.PlayerName(coop.VotePlayers[i])).ToList();
                v.SetVotes(who.Count > 0 ? string.Join("\n", who) : "");
            }
            foreach (var (line, from, to) in lines)
            {
                int fi = run.Visited.IndexOf(from);
                bool onPath = fi >= 0 && fi + 1 < run.Visited.Count && run.Visited[fi + 1] == to;
                line.color = onPath ? pathColor : lineColor;
            }

            moneyText.text = Texts.T("map.04", run.Coins, run.Cloth);
            partyText.text = string.Join("\n", run.Party.Select(m =>
                Texts.T("map.05", m.Def.Name, (RunSession.IsMulti ? $" ({RunSession.SlotOwnerName(m.Slot)})" : ""), m.Hp, m.MaxHp, m.Deck.Count) +
                (m.Equipment.Count > 0 ? Texts.T("map.06") + string.Join(", ", m.Equipment.Values.Select(e => e.Name)) : "")));

            restPanel.SetActive(run.Phase == RunPhase.Rest);
            if (restLabel != null)
                restLabel.text = (coop.Ready.Contains(RunSession.LocalPlayer) && RunSession.IsMulti ? Texts.T("battle.06") : Texts.T("map.07")) + RunSession.CountText(coop.Ready);
            if (run.Phase == RunPhase.Shop) shopScreen.Open(run);
            else if (shopScreen.gameObject.activeSelf) shopScreen.gameObject.SetActive(false);
            if (deckScreen.gameObject.activeSelf) deckScreen.Open(run);

            resultPanel.SetActive(run.Phase == RunPhase.Won || run.Phase == RunPhase.Lost);
            titleButton.gameObject.SetActive(run.CanSave || RunSession.IsMulti);
            if (RunSession.IsMulti && run.Phase == RunPhase.ChooseNode)
                Show(coop.VotePlayers.Contains(RunSession.LocalPlayer) ? Texts.T("map.08", RunSession.CountText(coop.VotePlayers)) : Texts.T("map.09"));
            // 판이 끝나면 이 PC에 영력 (멀티도 각자, 내가 조종한 캐릭터만, 한 판에 한 번)
            if (run.Phase == RunPhase.Won || run.Phase == RunPhase.Lost)
            {
                var award = MetaStore.AwardRun(run);
                if (award != null) lastAward = award;
                string extra = lastAward == null ? "" : Texts.T("map.spirit", lastAward.Value.score)
                    + string.Concat(lastAward.Value.unlocked.Select(id => Texts.T("map.unlocked", GameData.Db.Characters[id].Name)));
                if (run.Phase == RunPhase.Won) resultText.text = Texts.T("map.10") + extra;
                else resultText.text = Texts.T("map.11", run.Current.Floor) + extra;
            }
        }

        (int score, List<string> unlocked)? lastAward;

        void ScrollToCurrent()
        {
            if (scroll == null) return;
            int floor = run.Current != null ? run.Current.Floor : 1;
            scroll.verticalNormalizedPosition = Mathf.Clamp01((floor - 1f) / (run.Map.Floors + 1f));
        }

        void OnNodeClicked(MapNodeView v) => RunSession.Do(RunCommand.VoteNode(v.Node.Id));

        void Show(string error) { if (messageText != null) messageText.text = error ?? ""; }
    }
}
