using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using Mudang.Core.Run;
using Mudang.Data;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 전투 화면. 규칙은 Core.Battle이 계산하고, 이 클래스는 보여 주고 클릭을 명령으로 바꾼다.
    /// - 판 진행 중: 전투는 RunSession이 들고 있고 명령은 RunSession.Do()로 보냄 (멀티면 방장이 확인)
    /// - 이 씬에서 바로 Play: Inspector의 시험 파티 · 적 · 씨앗값으로 혼자 시험 전투
    /// 멀티: 지금 차례인 캐릭터의 손패와, 그 사람이 집은 카드 · 노리는 대상이 모두에게 보임. 주인만 조작.
    /// 자리(아군 3칸, 적 앞줄 2칸 · 뒷줄 2칸)는 씬의 빈 오브젝트 위치를 옮기면 된다.
    /// </summary>
    public class BattleScreen : MonoBehaviour
    {
        [Header("시험 전투 설정 (이 씬에서 바로 Play 할 때)")]
        [Tooltip("앞 · 가운데 · 뒤 순서. characters.csv의 아이디")]
        [SerializeField] string[] partyIds = { "park_gyuhyuk", "ha_young", "sim_yeore" };
        [Tooltip("enemies.csv의 아이디, 1~4마리")]
        [SerializeField] string[] enemyIds = { "mongdalgwi", "dalgyalgwisin", "mulgwisin" };
        [SerializeField] int seed = 1;
        [SerializeField] bool randomSeedEachTime = true;

        [Header("자리 (씬에서 위치 조정)")]
        [SerializeField] RectTransform[] allySlots = new RectTransform[3];       // 0 앞, 1 가운데, 2 뒤
        [SerializeField] RectTransform[] enemyFrontSlots = new RectTransform[2];
        [SerializeField] RectTransform[] enemyBackSlots = new RectTransform[2];

        [Header("목록이 들어갈 곳")]
        [SerializeField] RectTransform handArea;
        [SerializeField] RectTransform turnOrderArea;

        [Header("프리팹")]
        [SerializeField] UnitView unitViewPrefab;
        [SerializeField] CardView cardViewPrefab;
        [SerializeField] TurnOrderItem turnOrderItemPrefab;

        [Header("글 · 버튼")]
        [SerializeField] TMP_Text roundText;
        [SerializeField] RectTransform roundScroll; // 「N번째 바퀴」 뒤 두루마리 (2026-12-16 정지원)
        [SerializeField] float roundGap = 24f;             // 「N번째 바퀴」와 첫 순서 카드 사이
        [Tooltip("차례 끝 버튼 안 동그라미: 남은 에너지 숫자만 (2026-12-14 정지원)")]
        [SerializeField] TMP_Text energyText;
        [Tooltip("왼쪽 아래 뒤집힌 카드: 남은 덱 장 수")]
        [SerializeField] TMP_Text drawPileText;
        [Tooltip("오른쪽 아래 장비 4칸 (무기 · 방어구 · 장신구 · 부적), 지금 차례 캐릭터 것")]
        [SerializeField] EquipSlotView[] equipSlots = new EquipSlotView[4];
        [SerializeField] TMP_Text promptText;
        [SerializeField] TMP_Text logText;
        [SerializeField] int logLines = 14;
        [SerializeField] Button endTurnButton;
        [SerializeField] GameObject resultPanel;
        [SerializeField] TMP_Text resultText;
        [SerializeField] Button restartButton;
        [Tooltip("판 진행 중일 때 결과 화면에서 보상 · 지도로 넘어가는 버튼 (멀티: 모두 준비하면)")]
        [SerializeField] Button continueButton;
        [SerializeField] RewardScreen rewardScreen;
        [Tooltip("일시정지 (왼쪽 위 버튼 · Esc)")]
        [SerializeField] PauseMenu pauseMenu;

        [Header("연출 (공격 · 피격 · 숫자). 비우면 연출 없이 바로 바뀜")]
        [SerializeField] BattleFx fx;

        [Header("장단(콤보) 도움말 (2026-12-16): 버튼을 누를 때마다 켜고 끔")]
        [SerializeField] Button comboHelpButton;
        [SerializeField] TMP_Text comboHelpLabel;
        [SerializeField] GameObject comboHelpPanel;
        [SerializeField] TMP_Text comboHelpText;
        [SerializeField] Color comboNextColor = new Color(1f, 0.82f, 0.3f);
        bool comboHelpOn;

        [Header("손패 부채꼴 (2026-12-14 정지원)")]
        [SerializeField] float cardSpacing = 150f;      // 카드 사이 (많으면 좁아짐)
        [SerializeField] float maxHandWidth = 900f;
        [SerializeField] float fanAngle = 4f;           // 한 장마다 기울기 (도)
        [SerializeField] float fanArc = 7f;             // 가장자리로 갈수록 내려가는 정도
        [SerializeField] float hoverLift = 90f;
        [SerializeField] float hoverScale = 1.3f;
        [SerializeField] float hoverPush = 60f;         // 올린 카드 옆 카드가 비켜나는 거리
        [Tooltip("대상 없는 카드(선두 · 전체 · 무작위 · 자신 …)는 손패 칸 가운데에서 이만큼 위로 꺼내야 놓았을 때 발동")]
        [SerializeField] float playLineY = 230f;

        BattleCore battle;
        bool inRun;                                       // 판 진행 중 (아니면 이 씬만의 시험 전투)
        readonly List<UnitView> unitViews = new List<UnitView>();
        readonly List<CardView> cardViews = new List<CardView>();
        readonly List<TurnOrderItem> orderItems = new List<TurnOrderItem>();
        int selectedCard = -1;                            // 대상을 고르는 중인 카드 (InstanceId)
        int hoverTarget = -1;
        int keyTarget = -1;                               // 키보드로 고른 대상 (← →)
        readonly List<int> discardPicks = new List<int>(); // 손패 버리기로 고른 카드
        string message = "";
        TMP_Text continueLabel;

        // 연출
        bool playing;                                      // 사건 연출 중 (조작 막음)
        readonly List<BattleEvent> fxQueue = new List<BattleEvent>();
        int fxNonce, fxSeq;
        bool introPending;                                 // 새 전투: 전환이 끝나면 「전투 시작」 글자 뒤에 연출 시작

        // 손패 잡기
        int hoveredCard = -1;                              // 마우스를 올린 카드 (InstanceId)
        CardView dragging;

        void Start()
        {
            comboHelpOn = Mudang.Run.GameSettings.ComboHelpAtStart;   // 설정: 전투를 시작할 때 장단 도움말 켜 두기
            endTurnButton.onClick.AddListener(OnEndTurn);
            if (comboHelpButton != null) comboHelpButton.onClick.AddListener(() => { comboHelpOn = !comboHelpOn; RefreshComboHelp(); });
            if (comboHelpPanel != null) comboHelpPanel.SetActive(false);
            restartButton.onClick.AddListener(StartTestBattle);
            continueButton.onClick.AddListener(() => RunSession.Do(RunCommand.Ready()));
            continueLabel = continueButton.GetComponentInChildren<TMP_Text>();
            rewardScreen.gameObject.SetActive(false);
            RunSession.Changed += OnChanged;
            RunSession.Message += Show;
            BackStack.Push(this, OnEscape);

            inRun = RunSession.Current != null;
            if (inRun) OnChanged();
            else StartTestBattle();
        }

        void OnDestroy()
        {
            RunSession.Changed -= OnChanged;
            RunSession.Message -= Show;
        }

        void Update()
        {
            // 오른쪽 클릭: 고른 카드 취소 (Esc는 BackStack → OnEscape)
            if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame && selectedCard >= 0) CancelSelection();
            HandleKeys();
        }

        /// <summary>Esc: 고른 카드 · 버릴 카드 취소, 없으면 일시정지.</summary>
        void OnEscape()
        {
            if (selectedCard >= 0) { CancelSelection(); return; }
            if (discardPicks.Count > 0) { discardPicks.Clear(); Refresh(); return; }
            if (pauseMenu != null) pauseMenu.Open();
        }

        void CancelSelection()
        {
            selectedCard = -1;
            keyTarget = -1;
            hoveredCard = -1;
            message = "";
            SendSelection();
            Refresh();
        }

        // ================= 키보드 (2026-12-16 정지원, 설정 → 조작에서 바꿈) =================
        // 카드 키(기본 1~0 · - · =): 손패 왼쪽부터 1~12번째 카드를 고름 → 같은 키 한 번 더 (또는 Space · Enter) = 냄
        // 대상이 필요한 카드: ← →로 대상을 바꾼 뒤 같은 키 · Space · Enter. 버리기: 카드 키로 고르고 빼기

        void HandleKeys()
        {
            if (battle == null || (pauseMenu != null && pauseMenu.IsOpen) || Mudang.UI.SceneFade.Busy) return;
            if (KeyBindings.Pressed(GameKey.ComboHelp) && comboHelpButton != null) { comboHelpOn = !comboHelpOn; RefreshComboHelp(); }
            if (playing || dragging != null || !MyTurn(out var actor)) return;
            if (rewardScreen.gameObject.activeSelf || resultPanel.activeSelf) return;
            if (KeyBindings.Pressed(GameKey.EndTurn)) { if (endTurnButton.interactable) OnEndTurn(); return; }
            for (int i = 0; i <= (int)GameKey.Card12; i++)
                if (KeyBindings.Pressed((GameKey)i))
                {
                    if (i < actor.Hand.Count) OnCardKey(actor, actor.Hand[i]);
                    return;
                }
            if (Selected == null) return;
            if (KeyBindings.Pressed(GameKey.TargetLeft)) MoveTarget(-1);
            else if (KeyBindings.Pressed(GameKey.TargetRight)) MoveTarget(+1);
            else if (KeyBindings.ConfirmPressed()) PlaySelected(actor);
        }

        void OnCardKey(AllyUnit actor, CardInstance card)
        {
            if (battle.PendingDiscard > 0)
            {
                var v = cardViews.FirstOrDefault(c => c.gameObject.activeSelf && c.Card == card);
                if (v != null) OnCardClicked(v);
                return;
            }
            if (selectedCard == card.InstanceId) { PlaySelected(actor); return; }
            var why = battle.CantPlay(actor, card);
            if (why != null) { message = why; Refresh(); return; }
            selectedCard = card.InstanceId;
            hoveredCard = card.InstanceId;   // 고른 카드를 위로 올려 보여 줌
            keyTarget = NeedsTarget(card.Def.Target) ? NextTarget(card, -1, 0) : -1;
            hoverTarget = keyTarget;
            message = "";
            SendSelection();
            Refresh();
        }

        void PlaySelected(AllyUnit actor)
        {
            var card = Selected;
            if (card == null) return;
            int target = -1;
            if (NeedsTarget(card.Def.Target))
            {
                var t = keyTarget >= 0 ? battle.FindUnit(keyTarget) : null;
                if (t == null || !IsSelectableFor(card, t)) { MoveTarget(+1); return; }   // 대상이 없으면 먼저 고름
                target = t.UnitId;
            }
            selectedCard = -1;
            keyTarget = -1;
            hoveredCard = -1;
            Send(RunCommand.PlayCard(actor.UnitId, card.InstanceId, target));
        }

        void MoveTarget(int dir)
        {
            var card = Selected;
            if (card == null || !NeedsTarget(card.Def.Target)) return;
            keyTarget = NextTarget(card, keyTarget, dir);
            hoverTarget = keyTarget;
            SendSelection();
            Refresh();
        }

        /// <summary>고를 수 있는 대상을 화면 왼쪽부터 줄 세워 from 다음 것 (from이 없으면 맨 왼쪽).</summary>
        int NextTarget(CardInstance card, int from, int dir)
        {
            var list = unitViews.Where(v => v.Unit != null && IsSelectableFor(card, v.Unit))
                                .OrderBy(v => v.transform.position.x).Select(v => v.Unit.UnitId).ToList();
            if (list.Count == 0) return -1;
            int i = list.IndexOf(from);
            if (i < 0) return list[0];
            return list[((i + dir) % list.Count + list.Count) % list.Count];
        }

        /// <summary>이 씬에서 바로 Play: Inspector 설정으로 혼자 시험 전투 (판과 상관없음).</summary>
        [Tooltip("시험 전투의 층 (0 = 적 장비 · 엘리트 호위 없음)")]
        [SerializeField] int testFloor = 0;

        public void StartTestBattle()
        {
            if (inRun) return;
            var db = GameData.Db;
            var setups = new List<AllySetup>();
            for (int i = 0; i < partyIds.Length && i < 3; i++)
            {
                if (string.IsNullOrEmpty(partyIds[i])) continue;
                if (!db.Characters.TryGetValue(partyIds[i], out var ch)) { Debug.LogError($"[전투] 캐릭터 아이디 「{partyIds[i]}」 없음"); continue; }
                setups.Add(new AllySetup { CharacterId = ch.Id, Slot = i, Hp = ch.MaxHp, DeckCardIds = db.BuildStarterDeck(ch.Id) });
            }
            var enemies = enemyIds.Where(id => !string.IsNullOrEmpty(id)).Take(4).ToList();
            foreach (var id in enemies.Where(id => !db.Enemies.ContainsKey(id)).ToList())
            {
                Debug.LogError($"[전투] 적 아이디 「{id}」 없음");
                enemies.Remove(id);
            }
            battle = new BattleCore(db, setups, enemies, randomSeedEachTime ? Random.Range(1, int.MaxValue) : seed, testFloor);
            battle.Start();
            selectedCard = -1;
            discardPicks.Clear();
            message = "";
            Present();
        }

        void OnChanged()
        {
            var run = RunSession.Current;
            if (run == null) return;
            if (RunSession.CurrentBattle != null)
            {
                if (battle == null || battle.CurrentActor?.UnitId != RunSession.CurrentBattle.CurrentActor?.UnitId) { selectedCard = -1; discardPicks.Clear(); }
                battle = RunSession.CurrentBattle;
                Present();
            }
            if (run.Phase == RunPhase.Reward)
            {
                resultPanel.SetActive(false);
                rewardScreen.Show(run);
            }
        }

        // ================= 보여 주기 =================

        bool MyTurn(out AllyUnit actor)
        {
            actor = battle?.CurrentActor as AllyUnit;
            return actor != null && battle.State == BattleState.Running && (!inRun || RunSession.ControlsSlot(actor.Slot));
        }

        void BuildUnitViews()
        {
            foreach (var v in unitViews) Destroy(v.gameObject);
            unitViews.Clear();

            foreach (var a in battle.Allies)
                unitViews.Add(Spawn(a, allySlots[Mathf.Clamp(a.Slot, 0, allySlots.Length - 1)]));

            int front = 0, back = 0;
            foreach (var e in battle.Enemies)
            {
                // 한 줄에 2칸. 넘치면 다른 줄 빈칸으로
                RectTransform slot;
                if (e.Row == EnemyRow.Front && front < enemyFrontSlots.Length) slot = enemyFrontSlots[front++];
                else if (back < enemyBackSlots.Length) slot = enemyBackSlots[back++];
                else slot = enemyFrontSlots[front++];
                unitViews.Add(Spawn(e, slot));
            }
        }

        UnitView Spawn(Unit u, RectTransform slot)
        {
            var v = Instantiate(unitViewPrefab, slot);
            var rt = (RectTransform)v.transform;
            rt.anchoredPosition = Vector2.zero;
            v.Bind(u, OnUnitClicked, OnUnitHover);
            return v;
        }

        /// <summary>장단 도움말: 소리 5개 확률 · 콤보 11개 · 지금 차례 아군이 이어 온 소리에 맞는 콤보는 다음 소리를 금색으로.</summary>
        void RefreshComboHelp()
        {
            if (comboHelpLabel != null) comboHelpLabel.text = Texts.T(comboHelpOn ? "combo.help_close" : "combo.help_open");
            if (comboHelpPanel == null) return;
            comboHelpPanel.SetActive(comboHelpOn);
            if (!comboHelpOn || comboHelpText == null) return;
            var db = Mudang.Data.GameData.Db;
            int total = db.Sounds.Sum(s => s.weight);
            var sb = new System.Text.StringBuilder();
            sb.Append(Texts.T("combo.help_title")).Append('\n');
            sb.Append(Texts.T("combo.help_rule", battle != null ? battle.ComboPercent / 100f : 1.5f)).Append("\n\n");
            sb.Append(Texts.T("combo.help_sounds", string.Join("  ", db.Sounds.Select(s => $"{s.name} {s.weight * 100 / System.Math.Max(1, total)}%")))).Append("\n\n");
            var actor = battle?.CurrentActor as AllyUnit;
            var progress = actor != null ? battle.ComboProgress(actor).ToDictionary(x => x.combo, x => x.matched) : new System.Collections.Generic.Dictionary<ComboDef, int>();
            string gold = ColorUtility.ToHtmlStringRGB(comboNextColor);
            foreach (var c in db.Combos)
            {
                progress.TryGetValue(c, out int m);
                var beats = c.Beats.Select((b, i) =>
                {
                    string n = b >= 0 && b < db.Sounds.Count ? db.Sounds[b].name : "?";
                    return i < m ? $"<color=#999><s>{n}</s></color>" : i == m && m > 0 ? $"<color=#{gold}><b>{n}</b></color>" : n;
                });
                sb.Append(Texts.T("combo.help_row", c.Name, string.Join(" · ", beats))).Append('\n');
            }
            if (actor != null && actor.Beats.Count > 0)
                sb.Append('\n').Append(Texts.T("combo.help_now", actor.Name, string.Join(" ", actor.Beats.Select(b => b >= 0 && b < db.Sounds.Count ? db.Sounds[b].name : "?"))));
            comboHelpText.text = sb.ToString();
        }

        void Refresh()
        {
            RefreshComboHelp();
            if (battle == null) return;
            bool mine = MyTurn(out var myActor);
            var actor = battle.CurrentActor as AllyUnit;

            // 보스가 원귀를 부르면 적이 바뀜 → 다시 배치. 손님 PC는 판 모습이 올 때마다 같은 칸에 새 정보를 넣음
            // 연출 중에는 칸을 다시 만들거나 새 값으로 바꾸지 않음 (끝나면 맞춤)
            var ids = battle.AllUnits.Select(u => u.UnitId).ToList();
            bool rebuild = unitViews.Count != ids.Count || unitViews.Any(v => !ids.Contains(v.Unit.UnitId));
            bool fresh = rebuild && (!playing || unitViews.Count == 0);
            if (fresh) BuildUnitViews();
            if (!playing)
                foreach (var v in unitViews) v.Bind(battle.FindUnit(v.Unit.UnitId), OnUnitClicked, OnUnitHover);

            // 남의 차례면 그 사람이 집은 카드 · 노리는 대상을 보여 줌
            var coop = RunSession.Coop;
            int showCard = mine ? selectedCard : (inRun ? coop.SelectedCard : -1);
            int showTarget = mine ? -1 : (inRun ? coop.SelectedTarget : -1);
            if (selectedCard < 0) keyTarget = -1;
            if (!playing || fresh) // 막 만든 칸은 연출 중이어도 이름 · 체력을 한 번 채움
                foreach (var v in unitViews)
                {
                    v.Refresh(v.Unit == battle.CurrentActor, mine ? IsSelectable(v.Unit) : v.Unit.UnitId == showTarget);
                    v.SetAimed(mine && keyTarget >= 0 && v.Unit.UnitId == keyTarget);   // 키보드로 고른 대상
                }
            if (fresh && playing) // 막 만든 칸: 아직 연출 안 한 피해 · 회복 전 체력으로 (전투 시작 글자 동안 깎인 체력이 먼저 보이지 않게)
                foreach (var v in unitViews)
                {
                    var first = fxQueue.FirstOrDefault(e => e.Target == v.Unit.UnitId && (e.Kind == BattleEventType.Hit || e.Kind == BattleEventType.Heal));
                    if (first != null) v.ShowHp(first.HpAfter + (first.Kind == BattleEventType.Hit ? first.Amount : -first.Amount), false);
                }

            RefreshHand(actor, mine, showCard);
            RefreshTurnOrder();

            roundText.text = Texts.T("battle.01", battle.Round);
            energyText.text = actor != null ? actor.Energy.ToString() : "";
            if (drawPileText != null) drawPileText.text = actor != null ? actor.DrawPile.Count.ToString() : "";
            for (int i = 0; i < equipSlots.Length; i++)
            {
                if (equipSlots[i] == null) continue;
                equipSlots[i].gameObject.SetActive(actor != null);
                if (actor == null) continue;
                var slot = (EquipSlot)i;
                equipSlots[i].Bind(slot, actor.Equipment.FirstOrDefault(e => e.Slot == slot));
            }
            endTurnButton.interactable = mine && !playing && battle.PendingDiscard == 0;

            if (!mine && actor != null && battle.State == BattleState.Running)
                promptText.text = Texts.T("battle.03", RunSession.SlotOwnerName(actor.Slot), actor.Name) + (message.Length > 0 ? $"\n{message}" : "");
            else if (battle.PendingDiscard > 0)
                promptText.text = Texts.T("battle.04", battle.PendingDiscard - discardPicks.Count);
            else if (selectedCard >= 0 && Selected != null && !NeedsTarget(Selected.Def.Target))
                promptText.text = Texts.T("battle.key_again", Selected.Def.Name);
            else if (selectedCard >= 0)
                promptText.text = Texts.T("battle.05", actor?.Hand.FirstOrDefault(c => c.InstanceId == selectedCard)?.Def.Name);
            else promptText.text = message;

            logText.text = string.Join("\n", battle.Log.Skip(Mathf.Max(0, battle.Log.Count - logLines)));

            bool ended = battle.State != BattleState.Running;
            bool reward = inRun && RunSession.Current != null && RunSession.Current.Phase == RunPhase.Reward;
            resultPanel.SetActive(ended && !reward && !playing);
            restartButton.gameObject.SetActive(!inRun);
            continueButton.gameObject.SetActive(inRun);
            if (continueLabel != null && inRun)
                continueLabel.text = (RunSession.IsMulti && coop.Ready.Contains(RunSession.LocalPlayer) ? Texts.T("battle.06") : Texts.T("battle.07")) + RunSession.CountText(coop.Ready);
            if (battle.State == BattleState.Won)
                resultText.text = Texts.T("battle.08", battle.Round, battle.Grade) + (battle.CoinsStolen > 0 ? Texts.T("battle.09", battle.CoinsStolen) : "");
            else if (battle.State == BattleState.Lost) resultText.text = Texts.T("battle.10");
        }

        void RefreshHand(AllyUnit actor, bool mine, int showCard)
        {
            var hand = actor != null ? actor.Hand : new List<CardInstance>();
            while (cardViews.Count < hand.Count)
            {
                var cv = Instantiate(cardViewPrefab, handArea);
                cv.SetHandlers(OnCardHover, OnCardBeginDrag, OnCardDrag, OnCardEndDrag);
                cardViews.Add(cv);
            }
            for (int i = 0; i < cardViews.Count; i++)
            {
                bool on = i < hand.Count;
                cardViews[i].gameObject.SetActive(on);
                if (!on) continue;
                var c = hand[i];
                int cost = battle.CostOf(actor, c);
                bool selected = c.InstanceId == showCard || (mine && discardPicks.Contains(c.InstanceId));
                cardViews[i].Bind(c, cost, mine && (battle.CantPlay(actor, c) == null || battle.PendingDiscard > 0), selected, OnCardClicked);
            }
            LayoutHand();
        }

        /// <summary>부채꼴로 늘어놓기. 마우스를 올린 카드는 위로 · 크게 · 맨 앞에, 옆 카드는 비켜남.</summary>
        void LayoutHand()
        {
            var shown = cardViews.Where(c => c.gameObject.activeSelf).ToList();
            int n = shown.Count;
            if (n == 0) return;
            float spacing = n > 1 ? Mathf.Min(cardSpacing, maxHandWidth / (n - 1)) : 0;
            int h = shown.FindIndex(c => c.Card.InstanceId == hoveredCard && c != dragging);
            for (int i = 0; i < n; i++)
            {
                var c = shown[i];
                float k = i - (n - 1) / 2f;
                var pos = new Vector2(k * spacing, -k * k * fanArc);
                float rot = -k * fanAngle, scale = 1f;
                if (h >= 0 && i != h) pos.x += Mathf.Sign(i - h) * hoverPush / Mathf.Abs(i - h);
                if (i == h) { pos.y = hoverLift; rot = 0; scale = hoverScale; }
                c.SetPose(pos, rot, scale);
                c.transform.SetSiblingIndex(i);
            }
            if (h >= 0) shown[h].transform.SetAsLastSibling();
            if (dragging != null) dragging.transform.SetAsLastSibling();
        }

        void OnCardHover(CardView v, bool enter)
        {
            if (dragging != null) return;
            if (enter) hoveredCard = v.Card.InstanceId;
            else if (hoveredCard == v.Card.InstanceId) hoveredCard = -1;
            LayoutHand();
        }

        static bool NeedsTarget(CardTarget t) => t == CardTarget.Chosen || t == CardTarget.ChosenAlly || t == CardTarget.DownedAlly;

        void OnCardBeginDrag(CardView v, PointerEventData e)
        {
            if (playing || battle.PendingDiscard > 0 || !MyTurn(out var actor) || battle.CantPlay(actor, v.Card) != null)
            {
                e.pointerDrag = null; // 잡지 못함
                return;
            }
            dragging = v;
            hoveredCard = -1;
            v.BeginHold();
            selectedCard = v.Card.InstanceId;   // 대상 카드면 고를 수 있는 대상이 빛남
            hoverTarget = -1;
            message = "";
            SendSelection();
            Refresh();
        }

        void OnCardDrag(CardView v, PointerEventData e)
        {
            if (dragging != v) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(handArea, e.position, e.pressEventCamera, out var lp);
            bool above = lp.y > playLineY;
            bool target = NeedsTarget(v.Card.Def.Target);
            // 대상 카드는 위로 꺼내면 작아져서 대상을 가리지 않음 / 대상 없는 카드는 선을 넘으면 「놓으면 발동」 표시
            v.Hold(lp, target ? (above ? 0.6f : 1f) : (above ? 1.15f : 1f), !target && above);
        }

        void OnCardEndDrag(CardView v, PointerEventData e)
        {
            if (dragging != v) return;
            dragging = null;
            v.EndHold();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(handArea, e.position, e.pressEventCamera, out var lp);
            int card = v.Card.InstanceId;
            if (!MyTurn(out var actor) || playing) { selectedCard = -1; SendSelection(); Refresh(); return; }
            if (NeedsTarget(v.Card.Def.Target))
            {
                // 대상 위에 놓아야 발동
                var t = hoverTarget >= 0 ? battle.FindUnit(hoverTarget) : null;
                selectedCard = -1;
                if (t != null && IsSelectableFor(v.Card, t)) { Send(RunCommand.PlayCard(actor.UnitId, card, t.UnitId)); return; }
                SendSelection();
                Refresh();
                return;
            }
            selectedCard = -1;
            if (lp.y > playLineY) { Send(RunCommand.PlayCard(actor.UnitId, card, -1)); return; }
            SendSelection();
            Refresh();
        }

        void RefreshTurnOrder()
        {
            var order = battle.TurnOrder;
            while (orderItems.Count < order.Count) orderItems.Add(Instantiate(turnOrderItemPrefab, turnOrderArea));
            for (int i = 0; i < orderItems.Count; i++)
            {
                bool on = i < order.Count;
                orderItems[i].gameObject.SetActive(on);
                if (on) orderItems[i].Set(order[i], order[i] == battle.CurrentActor, i < battle.TurnIndex);
            }
            // 「N번째 바퀴」는 순서 카드 바로 앞(왼쪽)에 (2026-12-14 정지원)
            if (roundText != null && order.Count > 0)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(turnOrderArea);
                var first = (RectTransform)orderItems[0].transform;
                var rt = roundText.rectTransform;
                rt.pivot = new Vector2(1f, 0.5f);
                roundText.alignment = TextAlignmentOptions.Right;
                var left = first.TransformPoint(new Vector3(first.rect.xMin - roundGap, first.rect.center.y, 0));
                rt.position = left;
                if (roundScroll != null)
                {
                    rt.anchoredPosition -= new Vector2(64f, 0f); // 두루마리 오른쪽 축 자리
                    roundScroll.anchorMin = rt.anchorMin; roundScroll.anchorMax = rt.anchorMax; roundScroll.pivot = rt.pivot;
                    roundScroll.anchoredPosition = rt.anchoredPosition + new Vector2(58f, 0f);
                    roundScroll.sizeDelta = new Vector2(roundText.preferredWidth + 116f, rt.rect.height + 24f);
                }
            }
        }

        CardInstance Selected => (battle.CurrentActor as AllyUnit)?.Hand.FirstOrDefault(c => c.InstanceId == selectedCard);

        bool IsSelectable(Unit u) => IsSelectableFor(Selected, u);

        bool IsSelectableFor(CardInstance card, Unit u)
        {
            if (card == null || u == null || battle.State != BattleState.Running) return false;
            switch (card.Def.Target)
            {
                case CardTarget.Chosen: return !u.IsAlly && u.Alive;
                case CardTarget.ChosenAlly: return u.IsAlly && u.Alive;
                case CardTarget.DownedAlly: return u.IsAlly && u.Downed;
                default: return false;
            }
        }

        // ================= 클릭 → 명령 =================

        /// <summary>판 진행 중이면 RunSession으로 (멀티면 방장이 확인), 시험 전투면 바로.</summary>
        void Send(RunCommand c)
        {
            if (inRun) { RunSession.Do(c); return; }
            string error = c.Type switch
            {
                RunCommandType.PlayCard => battle.PlayCard(c.A, c.B, c.C >= 0 ? c.C : (int?)null),
                RunCommandType.EndTurn => battle.EndTurn(c.A),
                RunCommandType.Discard => battle.Discard(c.A, c.List),
                _ => null,
            };
            message = error ?? "";
            Present();
        }

        /// <summary>멀티: 내가 집은 카드 · 노리는 대상을 동료에게 보여 줌.</summary>
        void SendSelection()
        {
            if (inRun && RunSession.IsMulti) RunSession.Do(RunCommand.Select(selectedCard, selectedCard >= 0 ? hoverTarget : -1));
        }

        void OnCardClicked(CardView view)
        {
            if (playing || !MyTurn(out var actor)) return;
            var card = view.Card;

            if (battle.PendingDiscard > 0)
            {
                if (discardPicks.Contains(card.InstanceId)) discardPicks.Remove(card.InstanceId);
                else discardPicks.Add(card.InstanceId);
                if (discardPicks.Count == battle.PendingDiscard)
                {
                    var picks = discardPicks.ToList();
                    discardPicks.Clear();
                    Send(RunCommand.Discard(actor.UnitId, picks));
                }
                Refresh();
                return;
            }

            if (selectedCard == card.InstanceId) { selectedCard = -1; SendSelection(); Refresh(); return; }

            var t = card.Def.Target;
            if (t == CardTarget.Chosen || t == CardTarget.ChosenAlly || t == CardTarget.DownedAlly)
            {
                selectedCard = card.InstanceId;
                message = "";
                SendSelection();
                Refresh();
                return;
            }
            selectedCard = -1;
            Send(RunCommand.PlayCard(actor.UnitId, card.InstanceId, -1));
        }

        void OnUnitClicked(UnitView view)
        {
            if (playing || !MyTurn(out var actor) || selectedCard < 0) return;
            int card = selectedCard;
            selectedCard = -1;
            Send(RunCommand.PlayCard(actor.UnitId, card, view.Unit.UnitId));
        }

        void OnUnitHover(UnitView view, bool enter)
        {
            if (selectedCard < 0 || !MyTurn(out _)) return;
            int target = enter && IsSelectable(view.Unit) ? view.Unit.UnitId : -1;
            if (target == hoverTarget) return;
            hoverTarget = target;
            SendSelection();
        }

        void OnEndTurn()
        {
            if (playing || !MyTurn(out var actor)) return;
            selectedCard = -1;
            Send(RunCommand.EndTurn(actor.UnitId));
        }

        // ================= 연출 =================

        /// <summary>새 사건이 있으면 연출을 차례대로 돌리고, 끝나면 칸을 새 값으로 맞춤. 손패 · 글은 바로 바뀜.</summary>
        void Present()
        {
            if (battle == null) return;
            if (battle.Nonce != fxNonce) { fxNonce = battle.Nonce; fxSeq = 0; fxQueue.Clear(); introPending = fx != null; }
            var news = battle.Events.Where(e => e.Seq > fxSeq).ToList();
            if (news.Count > 0) fxSeq = news[news.Count - 1].Seq;
            if (fx != null) fxQueue.AddRange(news);
            // 연출할 게 있으면 먼저 「연출 중」으로: 칸이 결과(쓰러짐 · 체력)를 미리 보이지 않게
            bool start = fx != null && (fxQueue.Count > 0 || introPending) && !playing;
            if (start) playing = true;
            Refresh();
            if (start) StartCoroutine(PlayQueue());
        }

        System.Collections.IEnumerator PlayQueue()
        {
            playing = true;
            Refresh();
            if (introPending)
            {
                while (Mudang.UI.SceneFade.Busy) yield return null;
                introPending = false;
                yield return fx.Intro(Texts.T(IntroKey()));
            }
            while (fxQueue.Count > 0)
            {
                var batch = fxQueue.ToList();
                fxQueue.Clear();
                yield return fx.Play(batch, id => unitViews.FirstOrDefault(v => v.Unit != null && v.Unit.UnitId == id));
            }
            playing = false;
            Refresh();
        }

        static string IntroKey()
        {
            var node = RunSession.Current?.Current;
            if (node == null) return "fx.intro.battle";
            return node.Type == NodeType.Boss ? "fx.intro.boss" : node.Type == NodeType.Elite ? "fx.intro.elite" : "fx.intro.battle";
        }

        /// <summary>명령이 거절되면 이유를 보여 준다.</summary>
        void Show(string error)
        {
            message = error ?? "";
            if (battle != null && promptText != null) Refresh();
        }
    }
}
