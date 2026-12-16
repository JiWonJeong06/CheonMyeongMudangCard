using System;
using System.Linq;
using Mudang.Core.Data;
using Mudang.Core.Net;
using Mudang.Data;
using Mudang.Network;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Title
{
    /// <summary>
    /// 대기실 + 캐릭터 선택 (정지원 스케치: 자리 1 · 2 · 3, 설명 칸, 캐릭터 카드 줄, 큰 일러스트, 오른쪽 위 게임 시작).
    /// 캐릭터 카드 (2026-12-14 정지원): 위 자리 카드 · 아래 작은 카드 모두 일러스트 + 이름 / 직업군.
    /// 아래 줄은 [전체 · 수호 · 공격 · 지원] 탭, 순서는 직업군(수호 → 공격 → 지원) → 해금한 캐릭터 → 잠긴 캐릭터 → 준비 중, 그 안에서 가나다.
    /// 잠긴 캐릭터는 어둡게 「잠김 · 엽전」, 누르면 도감에서 해금하라고 알려 줌 (각자 자기 PC 해금, 2026-12-14 정지원).
    /// 자리 아래 [선택] = 그 자리에 앉기(내 자리가 됨), [선택 취소] = 자리 비우기(캐릭터도 빠짐).
    /// 큰 자리 칸(카드) = 캐릭터를 바꿀 내 자리 고르기 → 얼굴을 누르면 놓기 · 내 자리끼리 옮기기 · 바꾸기.
    /// 혼자 하기는 처음부터 세 자리 모두 내 자리.
    /// 멀티도 같은 화면: 왼쪽 위 빈 곳에 초대 코드와 접속자를 한 줄로 보여 준다.
    /// </summary>
    public class LobbyScreen : MonoBehaviour
    {
        static string[] SlotNames => new[] { Texts.T("lobby.01"), Texts.T("lobby.02"), Texts.T("lobby.03") };

        [Header("자리 1 · 2 · 3")]
        [SerializeField] Button[] slotButtons = new Button[3];
        [SerializeField] CharacterCardView[] slotCards = new CharacterCardView[3];
        [SerializeField] Color selectedColor = new Color(1f, 0.82f, 0.3f);   // 캐릭터를 바꿀 자리 · 그 자리 캐릭터 카드 테두리
        [SerializeField] Color inPartyColor = new Color(1f, 1f, 1f, 0.9f);   // 다른 자리에 놓인 캐릭터 카드 테두리
        [Tooltip("자리 칸 아래 [선택] 버튼 (자리를 먼저 고름)")]
        [SerializeField] Button[] selectButtons = new Button[3];
        [SerializeField] TMP_Text[] selectLabels = new TMP_Text[3];

        [Header("캐릭터 카드 줄 (탭에 맞는 카드만 앞에서부터, 남는 칸은 숨김)")]
        [SerializeField] Button[] faceButtons = new Button[9];
        [SerializeField] CharacterCardView[] faceCards = new CharacterCardView[9];
        [SerializeField] ScrollRect faceScroll;     // 얼굴 칸 줄: 10장만 보이고 나머지는 마우스 휠로 옆으로 (2026-12-14 정지원)
        [Tooltip("전체 · 수호 · 공격 · 지원")]
        [SerializeField] Button[] tabButtons = new Button[4];
        [SerializeField] TMP_Text[] tabLabels = new TMP_Text[4];
        [SerializeField] Button ownedButton;        // 「보유 중 □」: 켜면 해금한 캐릭터만 (2026-12-14 정지원)
        [SerializeField] TMP_Text ownedLabel;
        [SerializeField] Image ownedCheck;          // 네모 안 표시 (켜졌을 때만 보임)
        bool ownedOnly;
        [SerializeField] Color tabOn = new Color(0.85f, 0.65f, 0.3f);
        [SerializeField] Color tabOff = new Color(0.27f, 0.25f, 0.33f);

        [Header("설명 · 큰 일러스트")]
        [SerializeField] TMP_Text illustrationText;
        [SerializeField] Image illustrationImage;   // Resources/Illust/캐릭터아이디 그림 (없으면 이름 글자)
        [SerializeField] TMP_Text descriptionText;

        [Header("방 · 버튼")]
        [SerializeField] GameObject roomPanel;
        [SerializeField] TMP_Text codeText;
        [SerializeField] TMP_Text playersText;
        [SerializeField] TMP_Text messageText;
        [SerializeField] Button startButton;
        [SerializeField] TMP_Text startLabel;
        [SerializeField] Button backButton;
        [Tooltip("멀티 방장: 저장한 판을 이어서 (캐릭터 고정)")]
        [SerializeField] Button savedRunButton;
        [SerializeField] TMP_Text savedRunLabel;

        ILobby lobby;
        Action onBack;
        int selectedSlot;
        string previewCharacter;
        HeroInfo[] order;      // 지금 탭에 보이는 카드 순서 (character_info.csv)
        int tab;                    // 0 전체, 1 수호, 2 공격, 3 지원

        Material breeze; // 일러스트 산들바람 · 숨쉬기 (Resources/IllustBreeze.mat, 값은 재질에서 조절)

        void Awake()
        {
            // 그림 칸이 연결 안 된 예전 씬이면: 일러스트 글자 상자의 바탕 그림을 그림 칸으로 씀
            if (illustrationImage == null && illustrationText != null)
            {
                illustrationImage = illustrationText.transform.parent.GetComponent<Image>();
                if (illustrationImage != null)
                {
                    illustrationImage.color = Color.white; illustrationImage.preserveAspect = true;
                    var rt = (RectTransform)illustrationImage.transform; // 새 씬과 같은 자리 · 크기 (오른쪽 아래, 화면 1/3쯤)
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2(490, -40); rt.sizeDelta = new Vector2(900, 1000);
                    rt.SetAsFirstSibling();
                    // 새 씬처럼 흰 바탕
                    var bg = GetComponent<Image>(); if (bg != null) bg.color = Color.white;
                    illustrationText.color = new Color(0.2f, 0.2f, 0.25f);
                    if (messageText != null) messageText.color = new Color(0.75f, 0.2f, 0.1f);
                    var panelColor = new Color(0.22f, 0.22f, 0.27f);
                    var di = descriptionText != null ? descriptionText.transform.parent.GetComponent<Image>() : null; if (di != null) di.color = Color.clear;
                    if (descriptionText != null) descriptionText.color = new Color(0.1f, 0.1f, 0.12f);
                    var ri = roomPanel != null ? roomPanel.GetComponent<Image>() : null; if (ri != null) ri.color = panelColor;
                }
            }
            var breezeBase = Resources.Load<Material>("IllustBreeze");
            if (illustrationImage != null && breezeBase != null) illustrationImage.material = breeze = new Material(breezeBase);
            bool hasSelect = HasSelectButtons;
            for (int i = 0; i < slotButtons.Length; i++)
            {
                int k = i;
                if (hasSelect)
                {
                    slotButtons[i].onClick.AddListener(() => OnCard(k));
                    selectButtons[i].onClick.AddListener(() => OnSeat(k));
                }
                else slotButtons[i].onClick.AddListener(() => { if (lobby.State.Owner[k] == LobbyState.NoPlayer) lobby.Take(k); OnCard(k); }); // [선택] 버튼 없는 예전 씬
            }
            for (int i = 0; i < faceButtons.Length; i++)
            {
                int k = i;
                faceButtons[i].onClick.AddListener(() => OnFace(k));
            }
            for (int i = 0; i < tabButtons.Length; i++)
            {
                int k = i;
                if (tabButtons[i] != null) tabButtons[i].onClick.AddListener(() => { tab = k; BuildOrder(); Refresh(); if (faceScroll != null) faceScroll.horizontalNormalizedPosition = 0f; });
            }
            if (ownedButton != null) ownedButton.onClick.AddListener(() => { ownedOnly = !ownedOnly; BuildOrder(); Refresh(); if (faceScroll != null) faceScroll.horizontalNormalizedPosition = 0f; });
            startButton.onClick.AddListener(OnStart);
            backButton.onClick.AddListener(() => onBack?.Invoke());
            savedRunButton.onClick.AddListener(ToggleSavedRun);
        }

        bool HasSelectButtons => selectButtons != null && selectButtons.Length == LobbyState.Slots && selectButtons.All(b => b != null)
                                 && selectLabels != null && selectLabels.Length == LobbyState.Slots && selectLabels.All(t => t != null);

        /// <summary>저장한 판의 파티(자리 순서)로 고정하거나 풂.</summary>
        void ToggleSavedRun()
        {
            if (lobby.State.Locked) { ShowMessage(lobby.Lock(null) ?? Texts.T("lobby.04")); return; }
            var run = RunSaveStore.Load(GameData.Db, out var error);
            if (run == null) { ShowMessage(error ?? Texts.T("lobby.05")); return; }
            var party = run.Party.OrderBy(m => m.Slot).Select(m => m.Def.Id).ToList();
            ShowMessage(lobby.Lock(party) ?? Texts.T("lobby.06"));
        }

        /// <summary>Esc = [뒤로] (2026-12-16).</summary>
        public void Back() { if (backButton.interactable) backButton.onClick.Invoke(); }

        public void Open(ILobby lobby, Action back)
        {
            if (this.lobby != null) { this.lobby.Changed -= Refresh; this.lobby.Refused -= ShowMessage; }
            this.lobby = lobby;
            onBack = back;
            lobby.Changed += Refresh;
            lobby.Refused += ShowMessage;
            // 대기실이 방 준비(초대 코드)보다 먼저 열릴 수 있음 → 방 상태가 바뀌어도 다시 그림
            if (SessionManager.Instance != null) { SessionManager.Instance.Changed -= Refresh; SessionManager.Instance.Changed += Refresh; }
            tab = 0;
            BuildOrder();
            selectedSlot = -1; // 캐릭터를 바꿀 내 자리 (큰 칸을 눌러 고름)
            previewCharacter = null;
            messageText.text = "";
            gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            if (lobby != null) { lobby.Changed -= Refresh; lobby.Refused -= ShowMessage; }
            if (SessionManager.Instance != null) SessionManager.Instance.Changed -= Refresh;
            lobby = null;
            gameObject.SetActive(false);
        }

        void OnDestroy() { Close(); if (breeze != null) Destroy(breeze); }

        // 엽전 · 해금 · 신내림이 바뀌면 (개발자 키 포함) 바로 다시 그림
        void OnEnable() => MetaStore.Changed += OnMetaChanged;
        void OnDisable() => MetaStore.Changed -= OnMetaChanged;
        void OnMetaChanged() { if (lobby != null) Refresh(); }

        void ShowMessage(string m) { if (messageText != null) messageText.text = m; }

        /// <summary>큰 자리 칸(카드): 내 자리면 캐릭터를 바꿀 자리로 고름, 아니면 보기만.</summary>
        void OnCard(int slot)
        {
            var s = lobby.State;
            messageText.text = "";
            previewCharacter = s.Character[slot];
            if (s.Owner[slot] == lobby.LocalPlayer || s.Owner[slot] == LobbyState.NoPlayer && !HasSelectButtons) selectedSlot = slot;
            else if (s.Owner[slot] == LobbyState.NoPlayer) ShowMessage(Texts.T("lobby.sit_first"));
            Refresh();
        }

        /// <summary>[선택]: 빈 자리에 앉기 / [선택 취소]: 내 자리 비우기 (캐릭터도 빠짐).</summary>
        void OnSeat(int slot)
        {
            var s = lobby.State;
            messageText.text = "";
            if (s.Owner[slot] == LobbyState.NoPlayer) { lobby.Take(slot); selectedSlot = slot; previewCharacter = null; }
            else if (s.Owner[slot] == lobby.LocalPlayer) { lobby.Release(slot); if (selectedSlot == slot) selectedSlot = -1; previewCharacter = null; }
            Refresh();
        }

        /// <summary>직업군 → 해금 → 잠김 → 준비 중 → 가나다 (2026-12-14 정지원). 탭이 고른 직업군만.</summary>
        void BuildOrder()
        {
            order = Order(GameData.Db, tab);
            if (ownedOnly) order = order.Where(c => !c.Upcoming && MetaStore.IsUnlocked(c.Id)).ToArray();
        }

        /// <summary>도감과 같은 순서. tab 0 = 전체, 1~3 = 수호 · 공격 · 지원, 4~7 = 소속(천명 · 인명 · 지명 · 호연파, 도감만).
        /// 대기실(lobby)에는 이름이 아직 없는 캐릭터(「???」)를 뺌.</summary>
        public static HeroInfo[] Order(GameDatabase db, int tab, bool lobby = true) =>
            db.HeroInfos.Where(c => !(lobby && c.Unnamed))
                .Where(c => tab == 0 || (tab <= 3 ? (int)c.Role == tab - 1 : c.Group == HeroInfo.Groups[tab - 4]))
                .OrderBy(c => (int)c.Role)
                .ThenBy(c => c.Upcoming ? 2 : MetaStore.IsUnlocked(c.Id) ? 0 : 1)
                .ThenBy(c => c.Name, StringComparer.Ordinal)
                .ToArray();

        void OnFace(int index)
        {
            if (index >= order.Length || order[index].Upcoming) return;
            var id = order[index].Id;
            previewCharacter = id;
            messageText.text = "";
            if (!MetaStore.IsUnlocked(id)) ShowMessage(Texts.T("lobby.locked", order[index].Name, order[index].Price, MetaStore.Coins));
            else if (selectedSlot < 0) ShowMessage(Array.IndexOf(lobby.State.Owner, lobby.LocalPlayer) >= 0 ? Texts.T("lobby.select_first") : Texts.T("lobby.sit_first"));
            else if (lobby.State.Owner[selectedSlot] == lobby.LocalPlayer) lobby.Pick(selectedSlot, id);
            else ShowMessage(Texts.T("lobby.07"));
            Refresh();
        }

        void OnStart()
        {
            var why = lobby.State.CanStart();
            if (why != null) { ShowMessage(why); return; }
            if (!lobby.IsMulti) { RunSession.StartNew(lobby.State.PartyInSlotOrder()); return; }

            // 멀티 방장: 새 판 또는 저장한 판 → 모두 지도로
            Mudang.Core.Run.RunState run;
            if (lobby.State.Locked)
            {
                run = RunSaveStore.Load(GameData.Db, out var error);
                if (run == null) { ShowMessage(error ?? Texts.T("lobby.08")); return; }
            }
            else
            {
                RunSaveStore.Delete();
                run = new Mudang.Core.Run.RunState(GameData.Db, lobby.State.PartyInSlotOrder(), UnityEngine.Random.Range(1, int.MaxValue));
            }
            RunSession.StartMultiHost(run, lobby.State.Owner);
        }

        void Refresh()
        {
            if (lobby == null) return;
            var s = lobby.State;
            var db = GameData.Db;
            int me = lobby.LocalPlayer;

            // 고른 자리가 남의 자리가 됐으면(거절 · 다른 사람이 먼저 앉음) 고르기 풂
            if (selectedSlot >= 0 && s.Owner[selectedSlot] != me && s.Owner[selectedSlot] != LobbyState.NoPlayer) selectedSlot = -1;

            for (int i = 0; i < LobbyState.Slots; i++)
            {
                string who = s.Owner[i] == LobbyState.NoPlayer ? null : PlayerName(s, s.Owner[i]) + (s.Owner[i] == me ? Texts.T("lobby.11") : "");
                var card = slotCards[i];
                if (s.Character[i] != null) card.Show(db.Characters[s.Character[i]]);
                else card.ShowEmpty(Texts.T("lobby.09"));
                card.SetHeader(SlotNames[i], lobby.IsMulti ? who : null);
                card.SetGlow(i == selectedSlot, selectedColor);
                if (HasSelectButtons)
                {
                    selectButtons[i].gameObject.SetActive(lobby.IsMulti); // 혼자 하기는 처음부터 세 자리 모두 내 자리라 [선택] 필요 없음 (2026-12-14 정지원)
                    bool takenByOther = s.Owner[i] != LobbyState.NoPlayer && s.Owner[i] != me;
                    selectButtons[i].interactable = !takenByOther;
                    bool mine = s.Owner[i] == me;
                    selectButtons[i].image.color = mine ? Color.white : new Color(0.62f, 0.6f, 0.58f);   // 크림 버튼 그림에 곱하는 색 (2026-12-16 UI 시트)
                    selectLabels[i].text = mine ? Texts.T("lobby.unselect") : takenByOther ? Texts.T("lobby.taken") : Texts.T("lobby.select");
                }
            }

            for (int i = 0; i < faceButtons.Length; i++)
            {
                bool has = i < order.Length;
                faceButtons[i].gameObject.SetActive(has);
                if (!has) continue;
                var card = faceCards[i];
                faceButtons[i].interactable = true; // 준비 중도 켜 둠: 누르면 아무 일 없음 (꺼 두면 버튼이 회색으로 덮음)
                if (order[i].Upcoming)
                {
                    card.ShowUnknown(order[i].Role, order[i].Name, order[i].Id);
                    card.SetGlow(false, default);
                    continue;
                }
                var c = db.Characters[order[i].Id];
                int inSlot = Array.IndexOf(s.Character, c.Id);
                if (MetaStore.IsUnlocked(c.Id)) card.Show(c);
                else card.ShowLocked(c, order[i].Price);
                card.SetGlow(inSlot >= 0, inSlot == selectedSlot ? selectedColor : inPartyColor);
            }
            for (int i = 0; i < tabButtons.Length; i++)
            {
                if (tabButtons[i] == null) continue;
                tabButtons[i].image.color = i == tab ? tabOn : tabOff;
                if (i == 0 && ownedButton != null)
                {
                    ownedButton.image.color = ownedOnly ? tabOn : tabOff;
                    if (ownedLabel != null) ownedLabel.text = Texts.T("lobby.owned");
                    if (ownedCheck != null) ownedCheck.enabled = ownedOnly;
                }
                if (tabLabels[i] != null) tabLabels[i].text = i == 0 ? Texts.T("lobby.tab_all") : Texts.Tr(Korean.Name((ClassRole)(i - 1)));
            }

            var show = previewCharacter ?? (selectedSlot >= 0 ? s.Character[selectedSlot] : null);
            if (show != null && db.Characters.TryGetValue(show, out var d))
            {
                var art = Resources.Load<Sprite>("Illust/" + d.Id);
                if (illustrationImage != null)
                {
                    illustrationImage.sprite = art; illustrationImage.enabled = art != null;
                    if (breeze != null) breeze.SetTexture("_FlexTex", art != null ? Resources.Load<Texture2D>("IllustMask/" + d.Id) : null);
                    if (art != null) // 모든 캐릭터 화면 높이 그대로(1080), 화면 오른쪽 아래 구석에 붙임
                    {
                        var rt = (RectTransform)illustrationImage.transform;
                        const float h = 1080f;
                        float w = h * art.rect.width / art.rect.height;
                        rt.sizeDelta = new Vector2(w, h);
                        rt.anchoredPosition = new Vector2(960f - w / 2f, -540f + h / 2f);
                    }
                }
                else art = null;
                illustrationText.text = art != null ? "" : Texts.T("lobby.13", d.Name);
                descriptionText.paragraphSpacing = 4; // 패시브 · 궁극기 글이 들어가 촘촘하게 (2026-12-16)
                descriptionText.text = Describe(db, d);
            }
            else
            {
                illustrationText.text = "";
                if (illustrationImage != null) illustrationImage.enabled = false;
                descriptionText.text = Texts.T(lobby.IsMulti ? "lobby.14" : "lobby.14_solo");
            }

            roomPanel.SetActive(lobby.IsMulti);
            if (lobby.IsMulti)
            {
                var sm = SessionManager.Instance;
                codeText.text = sm != null && sm.InSession ? Texts.T("lobby.15", sm.JoinCode) : "";
                playersText.text = Texts.T("lobby.players_line", s.Players.Count(),
                    string.Join(" · ", s.Players.Select(p => PlayerName(s, p) + (p == me ? Texts.T("common.02") : ""))));
            }

            savedRunButton.gameObject.SetActive(lobby.IsMulti && lobby.IsHost && (RunSaveStore.Exists || s.Locked));
            savedRunLabel.text = s.Locked ? Texts.T("lobby.18") : Texts.T("lobby.19");
            startButton.gameObject.SetActive(lobby.IsHost);
            var why = s.CanStart();
            startButton.interactable = why == null;
            startLabel.text = why == null ? Texts.T("lobby.20") : Texts.T("lobby.21") + why + "</size>";
        }

        /// <summary>닉네임이 있으면 닉네임(방장은 「(방장)」을 붙임), 없으면 「방장 · 손님 N」.</summary>
        static string PlayerName(LobbyState s, int p)
        {
            var n = s.NameOf(p);
            if (n == null) return p == 0 ? Texts.T("lobby.22") : Texts.T("lobby.23", p);
            return p == 0 ? Texts.T("lobby.host_named", n) : n;
        }

        static string Describe(GameDatabase db, CharacterDef d)
        {
            string kind = d.Kind == AttackKind.Physical ? Texts.T("lobby.24") : Texts.T("lobby.25");
            return Texts.T("lobby.desc_name", d.Name) + "\n" +
                   Texts.T("lobby.desc_role", Texts.Tr(Korean.Name(d.Role)), kind) + "\n" +
                   Texts.T("lobby.28", d.MaxHp, d.Speed, d.EnergyPerTurn, d.HandSize).TrimEnd('\n') +
                   SkillLines(db, d);
        }

        /// <summary>패시브 · 궁극기: 이 PC 신내림의 지금 단계 설명만 (2026-12-16 정지원, 캐릭터 설명 대신).</summary>
        static string SkillLines(GameDatabase db, CharacterDef d)
        {
            var shin = MetaStore.Shin(d.Id);
            string s = "";
            var passive = db.GetSkill(d.Id, SkillKind.Passive, shin.Passive);
            if (passive != null) s += "\n" + Texts.T("lobby.passive", passive.Name, passive.Level, passive.Text);
            var ult = db.GetSkill(d.Id, SkillKind.Ultimate, shin.Ult);
            if (ult != null) s += "\n" + Texts.T("lobby.ult", ult.Name, ult.Level, ult.Text, ult.GaugeMax);
            return s;
        }
    }
}
