using System;
using System.Linq;
using Mudang.Core.Data;
using Mudang.Data;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Title
{
    /// <summary>
    /// 도감 (2026-12-14 정지원): 타이틀에서 연다. 왼쪽 = 탭(직업군별: 전체 · 수호 · 공격 · 지원 / 소속별: 천명 · 인명 · 지명 · 호연파) + 캐릭터 카드(대기실과 같은 순서, 이름 미정 「???」 포함), 가운데 = 캐릭터 소개, 그 밑 = 신내림 칸(아직 준비 중),
    /// 오른쪽 = 큰 일러스트. 잠긴 캐릭터는 [해금 — 엽전 N]으로 연다 (이 PC의 엽전, character_info.csv 값).
    /// </summary>
    public class CodexScreen : MonoBehaviour
    {
        [Header("왼쪽: 탭 · 카드")]
        [SerializeField] Button[] tabButtons = new Button[8];
        [SerializeField] TMP_Text[] tabLabels = new TMP_Text[8];
        [SerializeField] TMP_Text roleGroupLabel;
        [SerializeField] TMP_Text storyGroupLabel;
        [SerializeField] Button ownedButton;        // 「보유 중 □」: 켜면 해금한 캐릭터만 (대기실과 같은 버튼)
        [SerializeField] TMP_Text ownedLabel;
        [SerializeField] Image ownedCheck;
        bool ownedOnly;
        [SerializeField] Color tabOn = new Color(0.85f, 0.65f, 0.3f);
        [SerializeField] Color tabOff = new Color(0.27f, 0.25f, 0.33f);
        [SerializeField] Button[] cardButtons = new Button[13];
        [SerializeField] CharacterCardView[] cards = new CharacterCardView[13];
        [SerializeField] Color selectedColor = new Color(1f, 0.82f, 0.3f);

        [Header("가운데: 소개 · 신내림")]
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text coinsText;
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text infoText;
        [SerializeField] TMP_Text sinnaerimTitle;
        [SerializeField] TMP_Text[] sinnaerimSlots = new TMP_Text[5];
        [SerializeField] TMP_Text sinnaerimNote;

        [Header("오른쪽 · 버튼")]
        [SerializeField] Image illustrationImage;
        [SerializeField] TMP_Text illustrationMark;
        [SerializeField] Button unlockButton;
        [SerializeField] TMP_Text unlockLabel;
        [SerializeField] TMP_Text messageText;
        [SerializeField] Button backButton;

        int tab;
        string selected;
        HeroInfo[] order;
        Action onBack;
        Material breeze; // 대기실과 같은 일러스트 산들바람 · 숨쉬기 (Resources/IllustBreeze.mat)

        void Awake()
        {
            var breezeBase = Resources.Load<Material>("IllustBreeze");
            if (breezeBase != null) illustrationImage.material = breeze = new Material(breezeBase);
            for (int i = 0; i < tabButtons.Length; i++)
            {
                int k = i;
                tabButtons[i].onClick.AddListener(() => { tab = k; Refresh(); });
            }
            for (int i = 0; i < cardButtons.Length; i++)
            {
                int k = i;
                cardButtons[i].onClick.AddListener(() => { if (k < order.Length) { selected = order[k].Id; messageText.text = ""; Refresh(); } });
            }
            if (ownedButton != null) ownedButton.onClick.AddListener(() => { ownedOnly = !ownedOnly; Refresh(); });
            unlockButton.onClick.AddListener(OnUnlock);
            backButton.onClick.AddListener(() => { gameObject.SetActive(false); onBack?.Invoke(); });
        }

        void OnDestroy() { if (breeze != null) Destroy(breeze); }

        public void Open(Action back)
        {
            onBack = back;
            tab = 0;
            selected = null;
            gameObject.SetActive(true);
            messageText.text = "";
            Refresh();
        }

        void OnUnlock()
        {
            var info = Find(selected);
            if (info == null) return;
            var error = MetaStore.Unlock(info.Id);
            messageText.text = error ?? Texts.T("codex.unlocked_msg", info.Name);
            Refresh();
        }

        HeroInfo Find(string id) => id == null ? null : Array.Find(GameData.Db.HeroInfos.ToArray(), c => c.Id == id);

        void Refresh()
        {
            var db = GameData.Db;
            order = LobbyScreen.Order(db, tab, lobby: false);
            if (ownedOnly) order = order.Where(c => !c.Upcoming && MetaStore.IsUnlocked(c.Id)).ToArray();
            if (selected == null || Array.FindIndex(order, c => c.Id == selected) < 0) selected = order.Length > 0 ? order[0].Id : null;

            titleText.text = Texts.T("codex.title");
            coinsText.text = Texts.T("codex.coins", MetaStore.Coins);
            if (ownedButton != null)
            {
                ownedButton.image.color = ownedOnly ? tabOn : tabOff;
                if (ownedLabel != null) ownedLabel.text = Texts.T("lobby.owned");
                if (ownedCheck != null) ownedCheck.enabled = ownedOnly;
            }
            for (int i = 0; i < tabButtons.Length; i++)
            {
                tabButtons[i].image.color = i == tab ? tabOn : tabOff;
                tabLabels[i].text = i == 0 ? Texts.T("lobby.tab_all") : i <= 3 ? Korean.Name((ClassRole)(i - 1)) : HeroInfo.Groups[i - 4];
            }
            if (roleGroupLabel != null) roleGroupLabel.text = Texts.T("codex.by_role");
            if (storyGroupLabel != null) storyGroupLabel.text = Texts.T("codex.by_group");
            for (int i = 0; i < cardButtons.Length; i++)
            {
                bool has = i < order.Length;
                cardButtons[i].gameObject.SetActive(has);
                if (!has) continue;
                var c = order[i];
                if (c.Upcoming) cards[i].ShowUnknown(c.Role, c.Name, c.Id);
                else if (MetaStore.IsUnlocked(c.Id)) cards[i].Show(db.Characters[c.Id]);
                else cards[i].ShowLocked(db.Characters[c.Id], c.Price);
                cards[i].SetGlow(c.Id == selected, selectedColor);
            }

            var info = Find(selected);
            if (info == null) return;
            bool unlocked = !info.Upcoming && MetaStore.IsUnlocked(info.Id);
            nameText.text = Texts.T("codex.name", info.Name, Korean.Name(info.Role) + (info.Kind.HasValue ? " · " + Korean.Name(info.Kind.Value) : "") + " · " + info.Group);
            var lines = string.IsNullOrEmpty(info.Profile) ? $"<b>{info.Title}</b>" : Texts.T("codex.info", info.Title, info.Profile);
            if (!string.IsNullOrEmpty(info.Quote)) lines += "\n\n" + Texts.T("codex.quote", info.Quote);
            lines += "\n\n" + info.Story;
            var play = db.Characters.TryGetValue(info.Id, out var def) ? def.Description : info.Play;
            if (!string.IsNullOrEmpty(play)) lines += "\n\n" + Texts.T("codex.play", play);
            infoText.text = lines;

            sinnaerimTitle.text = Texts.T("codex.sinnaerim");
            for (int i = 0; i < sinnaerimSlots.Length; i++) sinnaerimSlots[i].text = Texts.T("codex.sin." + (i + 1));
            sinnaerimNote.text = Texts.T("codex.sin_note");

            // 큰 일러스트: 대기실과 같은 크기 (화면 높이 그대로, 오른쪽 아래 구석). 글 · 버튼은 왼쪽 칸과 아래 카드 줄에
            var art = Resources.Load<Sprite>("Illust/" + info.Id); // 준비 중이어도 그림이 있으면 보여 줌
            illustrationImage.sprite = art;
            illustrationImage.enabled = art != null;
            illustrationImage.color = Color.white; // 잠겨도 큰 일러스트는 어둡게 안 함 (카드 그림만 어둡게, 2026-12-14 정지원)
            if (breeze != null) breeze.SetTexture("_FlexTex", art != null ? Resources.Load<Texture2D>("IllustMask/" + info.Id) : null);
            if (art != null)
            {
                var rt = (RectTransform)illustrationImage.transform;
                const float h = 1080f;
                float w = h * art.rect.width / art.rect.height;
                rt.sizeDelta = new Vector2(w, h);
                rt.anchoredPosition = new Vector2(960f - w / 2f, -540f + h / 2f);
            }
            illustrationMark.text = art == null ? "?" : "";

            unlockButton.interactable = !info.Upcoming && !unlocked;
            unlockLabel.text = info.Upcoming ? Texts.T("codex.upcoming")
                             : unlocked ? Texts.T("codex.unlocked")
                             : Texts.T("codex.unlock", info.Price);
        }
    }
}
