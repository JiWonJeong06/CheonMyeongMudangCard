using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using Mudang.Data;
using Mudang.Run;
using Mudang.Core.Run;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 전투 화면 (싱글). 규칙은 Core.Battle이 계산하고, 이 클래스는 보여 주고 클릭을 명령으로 바꾼다.
    /// 시험할 파티 · 적 · 씨앗값은 Inspector에서 바꿔서 Play 하면 된다.
    /// 자리(아군 3칸, 적 앞줄 2칸 · 뒷줄 2칸)는 씬의 빈 오브젝트 위치를 옮기면 된다.
    /// </summary>
    public class BattleScreen : MonoBehaviour
    {
        [Header("시험 전투 설정 (Play 전에 바꾸기)")]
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
        [Tooltip("판 진행 중일 때 결과 화면에서 보상 · 지도로 넘어가는 버튼")]
        [SerializeField] Button continueButton;
        [SerializeField] RewardScreen rewardScreen;

        BattleCore battle;
        readonly List<UnitView> unitViews = new List<UnitView>();
        readonly List<CardView> cardViews = new List<CardView>();
        readonly List<TurnOrderItem> orderItems = new List<TurnOrderItem>();
        CardInstance selectedCard;                       // 대상을 고르는 중인 카드
        readonly List<int> discardPicks = new List<int>(); // 손패 버리기로 고른 카드
        string message = "";

        void Start()
        {
            endTurnButton.onClick.AddListener(OnEndTurn);
            restartButton.onClick.AddListener(StartBattle);
            continueButton.onClick.AddListener(OnContinue);
            rewardScreen.gameObject.SetActive(false);
            StartBattle();
        }

        void Update()
        {
            // 오른쪽 클릭 또는 Esc: 대상 고르기 취소
            bool cancel = (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
                          || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame);
            if (cancel && selectedCard != null) { selectedCard = null; message = ""; Refresh(); }
        }

        public void StartBattle()
        {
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

            // 판 진행 중이면 판의 파티 · 전투 구성으로, 아니면 Inspector의 시험 설정으로
            var run = RunSession.Current;
            battle = run != null && run.Phase == RunPhase.Battle
                ? run.CreateBattle()
                : new BattleCore(db, setups, enemies, randomSeedEachTime ? Random.Range(1, int.MaxValue) : seed);
            selectedCard = null;
            discardPicks.Clear();
            message = "";
            BuildUnitViews();
            battle.Start();
            Refresh();
        }

        // ================= 보여 주기 =================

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
            v.Bind(u, OnUnitClicked);
            return v;
        }

        void Refresh()
        {
            var actor = battle.CurrentActor as AllyUnit;

            // 보스가 원귀를 부르면 적이 바뀜 → 다시 배치
            if (unitViews.Count != battle.Allies.Count + battle.Enemies.Count
                || battle.Enemies.Any(e => !unitViews.Exists(v => v.Unit == e)))
                BuildUnitViews();

            foreach (var v in unitViews)
                v.Refresh(v.Unit == battle.CurrentActor, IsSelectable(v.Unit));

            RefreshHand(actor);
            RefreshTurnOrder();

            roundText.text = $"{battle.Round}번째 바퀴";
            energyText.text = actor != null ? $"{actor.Name}\n에너지 {actor.Energy} / {actor.Def.EnergyMax}" : "";
            endTurnButton.interactable = actor != null && battle.PendingDiscard == 0 && battle.State == BattleState.Running;

            if (battle.PendingDiscard > 0)
                promptText.text = $"버릴 카드를 {battle.PendingDiscard - discardPicks.Count}장 더 고르세요";
            else if (selectedCard != null)
                promptText.text = $"「{selectedCard.Def.Name}」 대상을 고르세요 (오른쪽 클릭 / Esc: 취소)";
            else promptText.text = message;

            logText.text = string.Join("\n", battle.Log.Skip(Mathf.Max(0, battle.Log.Count - logLines)));

            resultPanel.SetActive(battle.State != BattleState.Running);
            bool inRun = RunSession.Current != null && RunSession.Current.Phase == RunPhase.Battle;
            restartButton.gameObject.SetActive(!inRun);
            continueButton.gameObject.SetActive(inRun);
            if (battle.State == BattleState.Won)
                resultText.text = $"승리!\n{battle.Round}바퀴 · 성적 {battle.Grade}" + (battle.GoldStolen > 0 ? $"\n도둑맞은 돈 {battle.GoldStolen}" : "");
            else if (battle.State == BattleState.Lost) resultText.text = "전멸…\n성적 F";
        }

        void RefreshHand(AllyUnit actor)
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
                bool selected = c == selectedCard || discardPicks.Contains(c.InstanceId);
                cardViews[i].Bind(c, cost, cost <= actor.Energy || battle.PendingDiscard > 0, selected, OnCardClicked);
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

        bool IsSelectable(Unit u)
        {
            if (selectedCard == null || battle.State != BattleState.Running) return false;
            switch (selectedCard.Def.Target)
            {
                case CardTarget.Chosen: return !u.IsAlly && u.Alive;
                case CardTarget.ChosenAlly: return u.IsAlly && u.Alive;
                case CardTarget.DownedAlly: return u.IsAlly && u.Downed;
                default: return false;
            }
        }

        // ================= 클릭 → 명령 =================

        void OnCardClicked(CardView view)
        {
            var actor = battle.CurrentActor as AllyUnit;
            if (actor == null) return;
            var card = view.Card;

            if (battle.PendingDiscard > 0)
            {
                if (discardPicks.Contains(card.InstanceId)) discardPicks.Remove(card.InstanceId);
                else discardPicks.Add(card.InstanceId);
                if (discardPicks.Count == battle.PendingDiscard)
                {
                    Show(battle.Discard(actor.UnitId, discardPicks.ToList()));
                    discardPicks.Clear();
                }
                Refresh();
                return;
            }

            if (selectedCard == card) { selectedCard = null; Refresh(); return; }

            var t = card.Def.Target;
            if (t == CardTarget.Chosen || t == CardTarget.ChosenAlly || t == CardTarget.DownedAlly)
            {
                selectedCard = card;
                message = "";
                Refresh();
                return;
            }
            Show(battle.PlayCard(actor.UnitId, card.InstanceId));
            Refresh();
        }

        void OnUnitClicked(UnitView view)
        {
            var actor = battle.CurrentActor as AllyUnit;
            if (actor == null || selectedCard == null) return;
            var card = selectedCard;
            selectedCard = null;
            Show(battle.PlayCard(actor.UnitId, card.InstanceId, view.Unit.UnitId));
            Refresh();
        }

        void OnEndTurn()
        {
            var actor = battle.CurrentActor as AllyUnit;
            if (actor == null) return;
            selectedCard = null;
            Show(battle.EndTurn(actor.UnitId));
            Refresh();
        }

        /// <summary>판 진행: 결과를 판에 반영 → 보상 화면 → 지도.</summary>
        void OnContinue()
        {
            var run = RunSession.Current;
            if (run == null) return;
            Show(run.FinishBattle(battle));
            resultPanel.SetActive(false);
            if (run.Phase == RunPhase.Reward) rewardScreen.Show(run, RunSession.GoToMap);
            else RunSession.GoToMap(); // 전멸 · 보스 처치는 지도 화면에서 판 결과를 보여 줌
        }

        /// <summary>명령이 거절되면 이유를 보여 준다.</summary>
        void Show(string error) => message = error ?? "";
    }
}
