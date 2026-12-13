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
    /// 대기실 + 캐릭터 선택 (정지원 스케치: 자리 1 · 2 · 3, 설명 칸, 얼굴 9칸, 큰 일러스트, 오른쪽 위 게임 시작).
    /// 자리를 누르면 그 자리를 고르고(비어 있으면 맡기), 얼굴을 누르면 고른 자리에 그 캐릭터를 놓는다.
    /// 멀티면 왼쪽에 들어온 사람 목록과 초대 코드를 보여 준다.
    /// </summary>
    public class LobbyScreen : MonoBehaviour
    {
        static string[] SlotNames => new[] { Texts.T("lobby.01"), Texts.T("lobby.02"), Texts.T("lobby.03") };

        [Header("자리 1 · 2 · 3")]
        [SerializeField] Button[] slotButtons = new Button[3];
        [SerializeField] TMP_Text[] slotTexts = new TMP_Text[3];
        [SerializeField] Color mineColor = new Color(0.25f, 0.45f, 0.35f);
        [SerializeField] Color otherColor = new Color(0.3f, 0.3f, 0.38f);
        [SerializeField] Color emptyColor = new Color(0.18f, 0.18f, 0.2f);
        [SerializeField] Color selectedColor = new Color(0.85f, 0.65f, 0.3f);

        [Header("얼굴 9칸 (캐릭터 순서대로, 남는 칸은 비움)")]
        [SerializeField] Button[] faceButtons = new Button[9];
        [SerializeField] TMP_Text[] faceTexts = new TMP_Text[9];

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
        [SerializeField] Button releaseButton;
        [SerializeField] Button backButton;
        [Tooltip("멀티 방장: 저장한 판을 이어서 (캐릭터 고정)")]
        [SerializeField] Button savedRunButton;
        [SerializeField] TMP_Text savedRunLabel;

        ILobby lobby;
        Action onBack;
        int selectedSlot;
        string previewCharacter;
        string[] characterIds;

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
            for (int i = 0; i < slotButtons.Length; i++)
            {
                int k = i;
                slotButtons[i].onClick.AddListener(() => OnSlot(k));
            }
            for (int i = 0; i < faceButtons.Length; i++)
            {
                int k = i;
                faceButtons[i].onClick.AddListener(() => OnFace(k));
            }
            startButton.onClick.AddListener(OnStart);
            releaseButton.onClick.AddListener(() => lobby?.Release(selectedSlot));
            backButton.onClick.AddListener(() => onBack?.Invoke());
            savedRunButton.onClick.AddListener(ToggleSavedRun);
        }

        /// <summary>저장한 판의 파티(자리 순서)로 고정하거나 풂.</summary>
        void ToggleSavedRun()
        {
            if (lobby.State.Locked) { ShowMessage(lobby.Lock(null) ?? Texts.T("lobby.04")); return; }
            var run = RunSaveStore.Load(GameData.Db, out var error);
            if (run == null) { ShowMessage(error ?? Texts.T("lobby.05")); return; }
            var party = run.Party.OrderBy(m => m.Slot).Select(m => m.Def.Id).ToList();
            ShowMessage(lobby.Lock(party) ?? Texts.T("lobby.06"));
        }

        public void Open(ILobby lobby, Action back)
        {
            if (this.lobby != null) { this.lobby.Changed -= Refresh; this.lobby.Refused -= ShowMessage; }
            this.lobby = lobby;
            onBack = back;
            lobby.Changed += Refresh;
            lobby.Refused += ShowMessage;
            // 대기실이 방 준비(초대 코드)보다 먼저 열릴 수 있음 → 방 상태가 바뀌어도 다시 그림
            if (SessionManager.Instance != null) { SessionManager.Instance.Changed -= Refresh; SessionManager.Instance.Changed += Refresh; }
            characterIds = GameData.Db.Characters.Keys.ToArray();
            selectedSlot = 0;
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

        void ShowMessage(string m) { if (messageText != null) messageText.text = m; }

        void OnSlot(int slot)
        {
            selectedSlot = slot;
            messageText.text = "";
            var s = lobby.State;
            if (s.Owner[slot] == LobbyState.NoPlayer) lobby.Take(slot);
            previewCharacter = s.Character[slot];
            Refresh();
        }

        void OnFace(int index)
        {
            if (index >= characterIds.Length) return;
            var id = characterIds[index];
            previewCharacter = id;
            messageText.text = "";
            if (lobby.State.Owner[selectedSlot] == lobby.LocalPlayer) lobby.Pick(selectedSlot, id);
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

            for (int i = 0; i < LobbyState.Slots; i++)
            {
                var ch = s.Character[i] != null ? db.Characters[s.Character[i]].Name : Texts.T("lobby.09");
                string who = s.Owner[i] == LobbyState.NoPlayer ? Texts.T("lobby.10") : PlayerName(s.Owner[i]) + (s.Owner[i] == me ? Texts.T("lobby.11") : "");
                slotTexts[i].text = $"{SlotNames[i]}\n<size=130%>{ch}</size>\n{(lobby.IsMulti ? who : "")}";
                slotButtons[i].image.color = i == selectedSlot ? selectedColor
                    : s.Owner[i] == me ? mineColor : s.Owner[i] == LobbyState.NoPlayer ? emptyColor : otherColor;
            }

            for (int i = 0; i < faceButtons.Length; i++)
            {
                bool has = i < characterIds.Length;
                faceButtons[i].interactable = has;
                if (!has) { faceTexts[i].text = "?"; continue; }
                var c = db.Characters[characterIds[i]];
                int inSlot = Array.IndexOf(s.Character, c.Id);
                faceTexts[i].text = c.Name + (inSlot >= 0 ? Texts.T("lobby.12", inSlot + 1) : "");
            }

            var show = previewCharacter ?? s.Character[selectedSlot];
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
                descriptionText.text = Describe(db, d);
            }
            else
            {
                illustrationText.text = "";
                if (illustrationImage != null) illustrationImage.enabled = false;
                descriptionText.text = Texts.T("lobby.14");
            }

            roomPanel.SetActive(lobby.IsMulti);
            if (lobby.IsMulti)
            {
                var sm = SessionManager.Instance;
                codeText.text = sm != null && sm.InSession ? Texts.T("lobby.15", sm.JoinCode) : "";
                playersText.text = Texts.T("lobby.16") + string.Join("\n", s.Players.Select(p =>
                    Texts.T("lobby.17", PlayerName(p), (p == me ? Texts.T("common.02") : ""), string.Join(", ", Enumerable.Range(0, 3).Where(i => s.Owner[i] == p).Select(i => i + 1)))));
            }

            releaseButton.gameObject.SetActive(lobby.IsMulti && s.Owner[selectedSlot] == me);
            savedRunButton.gameObject.SetActive(lobby.IsMulti && lobby.IsHost && (RunSaveStore.Exists || s.Locked));
            savedRunLabel.text = s.Locked ? Texts.T("lobby.18") : Texts.T("lobby.19");
            startButton.gameObject.SetActive(lobby.IsHost);
            var why = s.CanStart();
            startButton.interactable = why == null;
            startLabel.text = why == null ? Texts.T("lobby.20") : Texts.T("lobby.21") + why + "</size>";
        }

        static string PlayerName(int p) => p == 0 ? Texts.T("lobby.22") : Texts.T("lobby.23", p);

        static string Describe(GameDatabase db, CharacterDef d)
        {
            string kind = d.Kind == AttackKind.Physical ? Texts.T("lobby.24") : Texts.T("lobby.25");
            string range = d.Range == AttackRange.Melee ? Texts.T("lobby.26") : Texts.T("lobby.27");
            var unique = db.Cards.Values.Where(c => c.OwnerCharacterId == d.Id).Select(c => c.Name);
            return $"<b>{d.Name}</b>  {Korean.Name(d.Role)} · {range} {kind}\n" +
                   Texts.T("lobby.28", d.MaxHp, d.Speed, d.EnergyPerTurn, d.HandSize) +
                   Texts.T("lobby.29", string.Join(", ", unique));
        }
    }
}
