using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using Mudang.Core.Run;
using Mudang.Data;
using Mudang.Run;
using TMPro;
using UnityEngine;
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
        [SerializeField] TMP_Text energyText;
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

        BattleCore battle;
        bool inRun;                                       // 판 진행 중 (아니면 이 씬만의 시험 전투)
        readonly List<UnitView> unitViews = new List<UnitView>();
        readonly List<CardView> cardViews = new List<CardView>();
        readonly List<TurnOrderItem> orderItems = new List<TurnOrderItem>();
        int selectedCard = -1;                            // 대상을 고르는 중인 카드 (InstanceId)
        int hoverTarget = -1;
        readonly List<int> discardPicks = new List<int>(); // 손패 버리기로 고른 카드
        string message = "";
        TMP_Text continueLabel;

        void Start()
        {
            endTurnButton.onClick.AddListener(OnEndTurn);
            restartButton.onClick.AddListener(StartTestBattle);
            continueButton.onClick.AddListener(() => RunSession.Do(RunCommand.Ready()));
            continueLabel = continueButton.GetComponentInChildren<TMP_Text>();
            rewardScreen.gameObject.SetActive(false);
            RunSession.Changed += OnChanged;
            RunSession.Message += Show;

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
            // 오른쪽 클릭 또는 Esc: 대상 고르기 취소
            bool cancel = (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
                          || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame);
            if (cancel && selectedCard >= 0) { selectedCard = -1; message = ""; SendSelection(); Refresh(); }
        }

        /// <summary>이 씬에서 바로 Play: Inspector 설정으로 혼자 시험 전투 (판과 상관없음).</summary>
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
            battle = new BattleCore(db, setups, enemies, randomSeedEachTime ? Random.Range(1, int.MaxValue) : seed);
            battle.Start();
            selectedCard = -1;
            discardPicks.Clear();
            message = "";
            Refresh();
        }

        void OnChanged()
        {
            var run = RunSession.Current;
            if (run == null) return;
            if (RunSession.CurrentBattle != null)
            {
                if (battle == null || battle.CurrentActor?.UnitId != RunSession.CurrentBattle.CurrentActor?.UnitId) { selectedCard = -1; discardPicks.Clear(); }
                battle = RunSession.CurrentBattle;
                Refresh();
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

        void Refresh()
        {
            if (battle == null) return;
            bool mine = MyTurn(out var myActor);
            var actor = battle.CurrentActor as AllyUnit;

            // 보스가 원귀를 부르면 적이 바뀜 → 다시 배치. 손님 PC는 판 모습이 올 때마다 같은 칸에 새 정보를 넣음
            var ids = battle.AllUnits.Select(u => u.UnitId).ToList();
            if (unitViews.Count != ids.Count || unitViews.Any(v => !ids.Contains(v.Unit.UnitId))) BuildUnitViews();
            foreach (var v in unitViews) v.Bind(battle.FindUnit(v.Unit.UnitId), OnUnitClicked, OnUnitHover);

            // 남의 차례면 그 사람이 집은 카드 · 노리는 대상을 보여 줌
            var coop = RunSession.Coop;
            int showCard = mine ? selectedCard : (inRun ? coop.SelectedCard : -1);
            int showTarget = mine ? -1 : (inRun ? coop.SelectedTarget : -1);
            foreach (var v in unitViews)
                v.Refresh(v.Unit == battle.CurrentActor, mine ? IsSelectable(v.Unit) : v.Unit.UnitId == showTarget);

            RefreshHand(actor, mine, showCard);
            RefreshTurnOrder();

            roundText.text = Texts.T("battle.01", battle.Round);
            string owner = actor != null && inRun && RunSession.IsMulti ? $" ({RunSession.SlotOwnerName(actor.Slot)})" : "";
            energyText.text = actor != null ? Texts.T("battle.02", actor.Name, owner, actor.Energy, actor.Def.EnergyMax) : "";
            endTurnButton.interactable = mine && battle.PendingDiscard == 0;

            if (!mine && actor != null && battle.State == BattleState.Running)
                promptText.text = Texts.T("battle.03", RunSession.SlotOwnerName(actor.Slot), actor.Name) + (message.Length > 0 ? $"\n{message}" : "");
            else if (battle.PendingDiscard > 0)
                promptText.text = Texts.T("battle.04", battle.PendingDiscard - discardPicks.Count);
            else if (selectedCard >= 0)
                promptText.text = Texts.T("battle.05", actor?.Hand.FirstOrDefault(c => c.InstanceId == selectedCard)?.Def.Name);
            else promptText.text = message;

            logText.text = string.Join("\n", battle.Log.Skip(Mathf.Max(0, battle.Log.Count - logLines)));

            bool ended = battle.State != BattleState.Running;
            bool reward = inRun && RunSession.Current != null && RunSession.Current.Phase == RunPhase.Reward;
            resultPanel.SetActive(ended && !reward);
            restartButton.gameObject.SetActive(!inRun);
            continueButton.gameObject.SetActive(inRun);
            if (continueLabel != null && inRun)
                continueLabel.text = (RunSession.IsMulti && coop.Ready.Contains(RunSession.LocalPlayer) ? Texts.T("battle.06") : Texts.T("battle.07")) + RunSession.CountText(coop.Ready);
            if (battle.State == BattleState.Won)
                resultText.text = Texts.T("battle.08", battle.Round, battle.Grade) + (battle.GoldStolen > 0 ? Texts.T("battle.09", battle.GoldStolen) : "");
            else if (battle.State == BattleState.Lost) resultText.text = Texts.T("battle.10");
        }

        void RefreshHand(AllyUnit actor, bool mine, int showCard)
        {
            var hand = actor != null ? actor.Hand : new List<CardInstance>();
            while (cardViews.Count < hand.Count) cardViews.Add(Instantiate(cardViewPrefab, handArea));
            for (int i = 0; i < cardViews.Count; i++)
            {
                bool on = i < hand.Count;
                cardViews[i].gameObject.SetActive(on);
                if (!on) continue;
                var c = hand[i];
                int cost = battle.CostOf(actor, c);
                bool selected = c.InstanceId == showCard || (mine && discardPicks.Contains(c.InstanceId));
                cardViews[i].Bind(c, cost, mine && (cost <= actor.Energy || battle.PendingDiscard > 0), selected, OnCardClicked);
            }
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
        }

        CardInstance Selected => (battle.CurrentActor as AllyUnit)?.Hand.FirstOrDefault(c => c.InstanceId == selectedCard);

        bool IsSelectable(Unit u)
        {
            var card = Selected;
            if (card == null || battle.State != BattleState.Running) return false;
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
            Show(error);
            Refresh();
        }

        /// <summary>멀티: 내가 집은 카드 · 노리는 대상을 동료에게 보여 줌.</summary>
        void SendSelection()
        {
            if (inRun && RunSession.IsMulti) RunSession.Do(RunCommand.Select(selectedCard, selectedCard >= 0 ? hoverTarget : -1));
        }

        void OnCardClicked(CardView view)
        {
            if (!MyTurn(out var actor)) return;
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
            if (!MyTurn(out var actor) || selectedCard < 0) return;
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
            if (!MyTurn(out var actor)) return;
            selectedCard = -1;
            Send(RunCommand.EndTurn(actor.UnitId));
        }

        /// <summary>명령이 거절되면 이유를 보여 준다.</summary>
        void Show(string error)
        {
            message = error ?? "";
            if (battle != null && promptText != null) Refresh();
        }
    }
}
