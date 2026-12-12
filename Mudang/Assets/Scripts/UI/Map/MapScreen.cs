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

        RunState run;
        readonly Dictionary<int, MapNodeView> views = new Dictionary<int, MapNodeView>();
        readonly List<(Image line, int from, int to)> lines = new List<(Image, int, int)>();

        void Start()
        {
            restButton.onClick.AddListener(() => { Show(run.Rest()); Refresh(); });
            deckButton.onClick.AddListener(() => deckScreen.Open(run));
            // 판 결과 → 타이틀로 (저장 파일은 판이 끝날 때 이미 지움)
            newRunButton.onClick.AddListener(() => { RunSaveStore.Delete(); RunSession.Current = null; RunSession.GoToTitle(); });
            // 지도에서 타이틀로: 칸을 고르는 때라 이미 저장돼 있음 → 타이틀의 「이어 하기」로 돌아옴
            titleButton.onClick.AddListener(() => { if (run.CanSave) RunSaveStore.Save(run); RunSession.Current = null; RunSession.GoToTitle(); });
            shopScreen.gameObject.SetActive(false);
            deckScreen.gameObject.SetActive(false);
            NewRunIfNeeded();
            Build();
            Refresh();
            ScrollToCurrent();
        }

        void NewRunIfNeeded()
        {
            if (RunSession.Current != null) { run = RunSession.Current; return; }
            if (continueSavedRun && RunSaveStore.Exists)
            {
                run = RunSaveStore.Load(GameData.Db, out var error);
                if (run != null) { RunSession.Current = run; Show("저장한 판을 이어서 해요"); return; }
                Show("저장 파일을 쓸 수 없어 새 판을 시작해요: " + error);
            }
            run = new RunState(GameData.Db, partyIds.Where(id => !string.IsNullOrEmpty(id)).Take(3).ToList(),
                randomSeedEachTime ? Random.Range(1, int.MaxValue) : seed);
            RunSession.Current = run;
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
            foreach (var v in views.Values)
                v.Refresh(choices.Contains(v.Node.Id), run.Current == v.Node, visited.Contains(v.Node.Id));
            foreach (var (line, from, to) in lines)
            {
                int fi = run.Visited.IndexOf(from);
                bool onPath = fi >= 0 && fi + 1 < run.Visited.Count && run.Visited[fi + 1] == to;
                line.color = onPath ? pathColor : lineColor;
            }

            moneyText.text = $"돈 {run.Gold}   옥구슬 {run.Jade}";
            partyText.text = string.Join("\n", run.Party.Select(m =>
                $"{m.Def.Name}  체력 {m.Hp}/{m.MaxHp}  덱 {m.Deck.Count}장" +
                (m.Equipment.Count > 0 ? "  장비: " + string.Join(", ", m.Equipment.Values.Select(e => e.Name)) : "")));

            restPanel.SetActive(run.Phase == RunPhase.Rest);
            if (run.Phase == RunPhase.Shop && !shopScreen.gameObject.activeSelf)
                shopScreen.Open(run, () => { Show(run.LeaveShop()); shopScreen.gameObject.SetActive(false); Refresh(); });

            // 저장: 칸을 고를 때(= 앞 칸을 마친 뒤)마다. 판이 끝나면 지움
            if (run.CanSave) RunSaveStore.Save(run);
            if (run.Phase == RunPhase.Won || run.Phase == RunPhase.Lost) RunSaveStore.Delete();
            resultPanel.SetActive(run.Phase == RunPhase.Won || run.Phase == RunPhase.Lost);
            titleButton.gameObject.SetActive(run.CanSave);
            if (run.Phase == RunPhase.Won) resultText.text = $"억쇠를 봉인했다!\n판 클리어\n돈 {run.Gold} · 옥구슬 {run.Jade}";
            else if (run.Phase == RunPhase.Lost) resultText.text = $"전멸…\n{run.Current.Floor}층에서 판이 끝났어요";

            // 전투 칸이면 (전투 씬에서 돌아왔는데 아직 전투면) 바로 전투로
            if (run.Phase == RunPhase.Battle) RunSession.GoToBattle();
        }

        void ScrollToCurrent()
        {
            if (scroll == null) return;
            int floor = run.Current != null ? run.Current.Floor : 1;
            scroll.verticalNormalizedPosition = Mathf.Clamp01((floor - 1f) / (run.Map.Floors + 1f));
        }

        void OnNodeClicked(MapNodeView v)
        {
            Show(run.Choose(v.Node.Id));
            Refresh();
        }

        void Show(string error) { if (messageText != null) messageText.text = error ?? ""; }
    }
}
