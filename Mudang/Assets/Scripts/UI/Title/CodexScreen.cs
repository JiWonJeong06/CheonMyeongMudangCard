using System;
using System.Linq;
using Mudang.Core.Data;
using Mudang.Core.Run;
using Mudang.Data;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Title
{
    /// <summary>
    /// 명부 (2026-12-14 정지원): 타이틀에서 연다. 왼쪽 = 탭(직업군별: 전체 · 수호 · 공격 · 지원 / 소속별: 천명 · 인명 · 지명 · 호연파) + 캐릭터 카드(대기실과 같은 순서, 이름 미정 「???」 포함),
    /// 가운데 = [소개 · 기술 · 영력] 쪽 (2026-12-16): 소개 글 / 패시브 · 궁극기 단계별 설명 / 영력 8칸 (스탯은 영력 포인트, 패시브 · 궁극기는 영력 포인트+, shinnaerim.csv),
    /// 오른쪽 = 큰 일러스트. 잠긴 캐릭터는 해금 퀘스트와 진행도를 보여 준다 (2026-12-19). 해금한 캐릭터는 [포인트 초기화] (무료).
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
        [SerializeField] TMP_Text sinnaerimNote;

        [Header("가운데 쪽: 소개 · 기술 · 신내림 (2026-12-16)")]
        [SerializeField] Button[] pageButtons = new Button[3];
        [SerializeField] TMP_Text[] pageLabels = new TMP_Text[3];
        [SerializeField] TMP_Text skillText;          // 기술 쪽: 패시브 · 궁극기
        [SerializeField] GameObject sinnaerimPanel;   // 신내림 쪽
        [SerializeField] TMP_Text[] shinTexts = new TMP_Text[8];      // 줄마다: 이름 · 단계 · 지금 → 다음
        [SerializeField] Button[] shinButtons = new Button[8];        // 줄마다: [엽전 N]
        [SerializeField] TMP_Text[] shinButtonLabels = new TMP_Text[8];
        [SerializeField] Color skillNowColor = new Color(0.55f, 0.3f, 0.1f);
        int page;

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
            for (int i = 0; i < pageButtons.Length; i++)
            {
                int k = i;
                if (pageButtons[i] != null) pageButtons[i].onClick.AddListener(() => { page = k; messageText.text = ""; Refresh(); });
            }
            for (int i = 0; i < shinButtons.Length; i++)
            {
                int k = i;
                if (shinButtons[i] != null) shinButtons[i].onClick.AddListener(() => OnBuyShin(k));
            }
            backButton.onClick.AddListener(() => { gameObject.SetActive(false); onBack?.Invoke(); });
        }

        void OnDestroy() { if (breeze != null) Destroy(breeze); }

        // 엽전 · 해금 · 신내림이 바뀌면 (개발자 키 포함) 바로 다시 그림
        void OnEnable() => MetaStore.Changed += OnMetaChanged;
        void OnDisable() => MetaStore.Changed -= OnMetaChanged;
        void OnMetaChanged() { if (order != null) Refresh(); }

        /// <summary>Esc = [뒤로] (2026-12-16).</summary>
        public void Back() { if (backButton.interactable) backButton.onClick.Invoke(); }

        public void Open(Action back)
        {
            onBack = back;
            tab = 0;
            page = 0;
            selected = null;
            gameObject.SetActive(true);
            messageText.text = "";
            Refresh();
        }

        /// <summary>해금한 캐릭터: 포인트 초기화 (무료).</summary>
        void OnUnlock()
        {
            var info = Find(selected);
            if (info == null || !MetaStore.IsUnlocked(info.Id)) return;
            MetaStore.ResetPoints(info.Id);
            messageText.text = Texts.T("codex.reset_msg", info.Name);
            Refresh();
        }

        void OnBuyShin(int row)
        {
            var info = Find(selected);
            if (info == null || row >= ShinLevels.Keys.Length) return;
            var key = ShinLevels.Keys[row];
            var error = MetaStore.BuyShin(info.Id, key);
            messageText.text = error ?? Texts.T("codex.shin_bought", ShinName(key, info.Id), MetaStore.Shin(info.Id).Get(key));
            Refresh();
        }

        static string ShinName(string key, string id)
        {
            var db = GameData.Db;
            if (key == "power")
                return db.Characters.TryGetValue(id, out var c) && c.Kind == AttackKind.Magic ? Texts.T("codex.shin.magic") : Texts.T("codex.shin.attack");
            return Texts.T("codex.shin." + key);
        }

        /// <summary>그 단계의 값 글 (0단계 = 「없음」).</summary>
        static string ShinValueText(string key, int level)
        {
            if (level <= 0) return Texts.T("codex.shin.none");
            if (key == "passive" || key == "ult") return Texts.T("codex.shin.level", level);
            return Texts.T("codex.shin.v." + key, GameData.Db.ShinValue(new ShinLevels().With(key, level), key));
        }

        string SkillPage(HeroInfo info, ShinLevels shin)
        {
            var db = GameData.Db;
            var sb = new System.Text.StringBuilder();
            foreach (var kind in new[] { SkillKind.Passive, SkillKind.Ultimate })
            {
                var first = db.GetSkill(info.Id, kind, 0);
                if (first == null) continue;
                int now = kind == SkillKind.Passive ? shin.Passive : shin.Ult;
                if (sb.Length > 0) sb.Append("\n");
                sb.Append(Texts.T(kind == SkillKind.Passive ? "codex.skill.passive" : "codex.skill.ult", first.Name,
                                  kind == SkillKind.Ultimate ? first.GaugeMax : 0)).Append("\n");
                for (int lv = 0; lv <= 2; lv++)
                {
                    var s = db.Skills.TryGetValue(SkillDef.Key(info.Id, kind, lv), out var d) ? d : null;
                    if (s == null) continue;
                    // 0단계는 전체 글, 1 · 2단계는 바뀐 점만 (2026-12-16 정지원)
                    string body = lv > 0 && !string.IsNullOrEmpty(s.Change) ? s.Change : s.Text;
                    string line = Texts.T("codex.skill.line", lv, body);
                    sb.Append(lv == now ? $"<color=#{ColorUtility.ToHtmlStringRGB(skillNowColor)}><b>{line}</b></color>" : $"<color=#777>{line}</color>").Append("\n");
                }
            }
            return sb.Length == 0 ? Texts.T("codex.skill.none") : sb.ToString();
        }

        void RefreshPages(HeroInfo info, bool unlocked)
        {
            for (int i = 0; i < pageButtons.Length; i++)
            {
                if (pageButtons[i] == null) continue;
                pageButtons[i].image.color = i == page ? tabOn : tabOff;
                pageLabels[i].text = Texts.T("codex.page." + i);
            }
            infoText.gameObject.SetActive(page == 0);
            if (skillText != null) skillText.gameObject.SetActive(page == 1);
            if (sinnaerimPanel != null) sinnaerimPanel.SetActive(page == 2);
            var shin = info.Upcoming ? new ShinLevels() : MetaStore.Shin(info.Id);
            if (page == 1 && skillText != null) skillText.text = SkillPage(info, shin);
            if (page != 2) return;

            var left = MetaStore.Data.Free(GameData.Db, info.Id);
            int lvNow = MetaStore.Data.Level(info.Id);
            sinnaerimTitle.text = unlocked ? Texts.T("codex.sinnaerim_points", left.points, lvNow, left.plus, MetaData.PlusOf(lvNow)) : Texts.T("codex.sinnaerim");
            sinnaerimNote.text = info.Upcoming ? Texts.T("codex.sin_upcoming") : unlocked ? Texts.T("codex.sin_note") : QuestText(info.Id);
            var db = GameData.Db;
            for (int i = 0; i < shinTexts.Length && i < ShinLevels.Keys.Length; i++)
            {
                var key = ShinLevels.Keys[i];
                var node = db.ShinNodes.Find(n => n.Key == key);
                int lv = shin.Get(key), max = node?.MaxLevel ?? 0;
                string next = lv < max ? ShinValueText(key, lv + 1) : Texts.T("codex.shin.max");
                shinTexts[i].text = Texts.T("codex.shin.row", ShinName(key, info.Id), lv, max, ShinValueText(key, lv), next);
                var price = db.ShinPrice(key, lv);
                var free = MetaStore.Data.Free(db, info.Id);
                bool plus = key == "passive" || key == "ult";
                bool can = unlocked && price != null && (plus ? free.plus : free.points) >= price.Value;
                shinButtons[i].interactable = can;
                shinButtons[i].image.color = can ? tabOn : new Color(tabOff.r, tabOff.g, tabOff.b, 0.55f); // 못 올리면 흐리게
                shinButtonLabels[i].text = info.Upcoming ? "—"
                                         : lv >= max ? Texts.T("codex.shin.max")
                                         : price == null ? Texts.T("codex.shin.no_price")
                                         : Texts.T(plus ? "codex.shin.buy_plus" : "codex.shin.buy", price.Value);
            }
        }

        HeroInfo Find(string id) => id == null ? null : Array.Find(GameData.Db.HeroInfos.ToArray(), c => c.Id == id);

        void Refresh()
        {
            var db = GameData.Db;
            order = LobbyScreen.Order(db, tab, lobby: false);
            if (ownedOnly) order = order.Where(c => !c.Upcoming && MetaStore.IsUnlocked(c.Id)).ToArray();
            if (selected == null || Array.FindIndex(order, c => c.Id == selected) < 0) selected = order.Length > 0 ? order[0].Id : null;

            titleText.text = Texts.T("codex.title");

            if (ownedButton != null)
            {
                ownedButton.image.color = ownedOnly ? tabOn : tabOff;
                if (ownedLabel != null) ownedLabel.text = Texts.T("lobby.owned");
                if (ownedCheck != null) ownedCheck.enabled = ownedOnly;
            }
            for (int i = 0; i < tabButtons.Length; i++)
            {
                tabButtons[i].image.color = i == tab ? tabOn : tabOff;
                tabLabels[i].text = i == 0 ? Texts.T("lobby.tab_all") : i <= 3 ? Texts.Tr(Korean.Name((ClassRole)(i - 1))) : Texts.Tr(HeroInfo.Groups[i - 4]);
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
                else cards[i].ShowLocked(db.Characters[c.Id]);
                cards[i].SetGlow(c.Id == selected, selectedColor);
            }

            var info = Find(selected);
            if (info == null) return;
            bool unlocked = !info.Upcoming && MetaStore.IsUnlocked(info.Id);
            coinsText.text = SpiritText(info, unlocked);
            nameText.text = Texts.T("codex.name", info.Name, Texts.Tr(Korean.Name(info.Role)) + (info.Kind.HasValue ? " · " + Texts.Tr(Korean.Name(info.Kind.Value)) : "") + " · " + Texts.Tr(info.Group));
            var lines = string.IsNullOrEmpty(info.Profile) ? $"<b>{info.Title}</b>" : Texts.T("codex.info", info.Title, info.Profile);
            if (!string.IsNullOrEmpty(info.Quote)) lines += "\n\n" + Texts.T("codex.quote", info.Quote);
            lines += "\n\n" + info.Story;
            var play = db.Characters.TryGetValue(info.Id, out var def) ? def.Description : info.Play;
            if (!string.IsNullOrEmpty(play)) lines += "\n\n" + Texts.T("codex.play", play);
            if (!info.Upcoming && !MetaStore.IsUnlocked(info.Id)) lines = $"<color=#B03030><b>{QuestText(info.Id)}</b></color>\n\n" + lines;
            infoText.text = lines;

            RefreshPages(info, unlocked);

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

            unlockButton.interactable = unlocked;
            unlockLabel.text = info.Upcoming ? Texts.T("codex.upcoming")
                             : unlocked ? Texts.T("codex.reset")
                             : Texts.T("codex.locked_progress", MetaStore.Data.QuestProgress(GameData.Db, info.Id).have, MetaStore.Data.QuestProgress(GameData.Db, info.Id).need);
        }

        /// <summary>위 칸: 영력 레벨 · 다음 레벨까지 점수 (잠긴 캐릭터는 비움).</summary>
        static string SpiritText(HeroInfo info, bool unlocked)
        {
            if (info.Upcoming || !unlocked) return "";
            int score = MetaStore.Data.Score(info.Id), lv = MetaData.LevelOf(score);
            var (have, need) = MetaData.LevelProgress(score);
            return Texts.T("codex.spirit", lv, need == 0 ? Texts.T("codex.shin.max") : $"{have}/{need}");
        }

        /// <summary>해금 퀘스트 글 + 진행도.</summary>
        public static string QuestText(string id)
        {
            var (have, need) = MetaStore.Data.QuestProgress(GameData.Db, id);
            return Texts.T("quest." + id, have, need);
        }
    }
}
