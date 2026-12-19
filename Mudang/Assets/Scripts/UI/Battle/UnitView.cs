using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 아군 · 적 한 명. 프리팹(Assets/Prefabs/UI/UnitView)에서 모양을 고친다.
    /// 몸(body): Resources/Units/아이디 프리팹(캐릭터 시트 + 애니메이터, UnitAnim)이 있으면 그것을 몸 안에 넣고,
    /// 없으면(적) Resources/Dot · DotIdle · DotAnim 그림을 장면마다 바꿔 보인다. 둘 다 없으면 색 네모 + 이름.
    /// </summary>
    public class UnitView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Header("연결")]
        [SerializeField] Image body;
        [SerializeField] TMP_Text nameText;
        [SerializeField] Image hpFill;
        [Tooltip("궁극기 게이지 막대 (머리 위, 아군만)")]
        [SerializeField] GameObject ultGaugeRoot;
        [SerializeField] Image ultGaugeFill;
        [SerializeField] TMP_Text hpText;
        [Tooltip("상태 아이콘. 순서: 방어도 · 보호막 · 공격력 · 마법력 · 반격 · 버팀 · 지킴 (그림은 Art/UI/StatusIcons)")]
        [SerializeField] GameObject[] statusIcons;
        [SerializeField] TMP_Text[] statusValues;  // 아이콘마다 숫자 (버팀 · 지킴은 비움)
        [SerializeField] GameObject statusTip;     // 아이콘에 마우스를 올리면 뜨는 설명 창
        [SerializeField] TMP_Text statusTipText;
        [SerializeField] TMP_Text infoText;        // 적: 앞줄 · 뒷줄 등 (아군은 비움)
        [Tooltip("아군 에너지 네모 칸 (최대 에너지만큼 보임). 적은 숨김")]
        [SerializeField] GameObject energyRoot;
        [SerializeField] Image[] energyCells;
        [SerializeField] GameObject intentRoot;    // 적의 뒤집힌 카드
        [SerializeField] TMP_Text intentText;
        [SerializeField] GameObject turnMarker;    // 지금 차례 표시
        [SerializeField] Image targetGlow;         // 고를 수 있는 대상 표시
        [SerializeField] Button button;

        [Header("아군 모습 (2026-12-14: 적 쪽을 보게 좌우 뒤집기, 1.5배)")]
        [SerializeField] float allyBodyScale = 1.5f;
        [SerializeField] bool allyBodyFlip = true;
        [SerializeField] Vector2 allyBodyOffset = new Vector2(0, 30); // 커진 만큼 이름과 안 겹치게 위로

        [Header("에너지 칸 색 (2026-12-14 정지원)")]
        [SerializeField] Color energyEmpty = new Color(0.35f, 0.35f, 0.38f);   // 빈 칸: 회색
        [SerializeField] Color energyNow = new Color(0.3f, 0.8f, 0.35f);       // 지금 에너지: 초록
        [SerializeField] Color energyNext = new Color(0.95f, 0.8f, 0.2f);      // 다음 차례에 더 받는 몫: 노랑

        [Header("궁극기 게이지 색 (2026-12-19 정지원: 하늘색, 다 차면 금색)")]
        [SerializeField] Color ultGaugeColor = new Color(0.45f, 0.8f, 1f);
        [SerializeField] Color ultGaugeFullColor = new Color(1f, 0.8f, 0.25f);

        [Header("색")]
        [SerializeField] Color allyColor = new Color(0.3f, 0.5f, 0.8f);
        [SerializeField] Color enemyColor = new Color(0.7f, 0.3f, 0.3f);
        [SerializeField] Color downedColor = new Color(0.25f, 0.25f, 0.25f);

        [Header("적 카드의 대상 힌트를 보여 줄지 (보안: 손님에게는 대상 힌트만 보냄)")]

        public Unit Unit { get; private set; }
        Action<UnitView> onClick;
        Action<UnitView, bool> onHover; // 멀티: 노리는 대상을 동료에게 보여 주기
        Sprite defaultSprite;
        Vector2 bodyBasePos;
        static readonly string[] StatusKeys = { "block", "shield", "attack", "spell", "counter", "undying", "cover" };
        readonly string[] statusTips = new string[StatusKeys.Length + Core.Data.FxInfo.Count];
        GameObject[] fxIcons;  // 버프 · 상태이상 아이콘 (반격 아이콘을 본떠 실행 중에 만듦, 둘째 줄)
        TMP_Text[] fxValues;
        static readonly Color fxGood = new Color(0.22f, 0.55f, 0.42f), fxBad = new Color(0.62f, 0.22f, 0.42f);
        int shownTip = -1;
        Sprite[] idleFrames;   // 아이들 모션 (Resources/DotIdle/아이디/00, 01, …). 없으면 첫 장면만
        float idleFps, idleTime;
        string boundKey;       // 같은 캐릭터를 다시 Bind하면 모습을 처음부터 다시 꾸미지 않음
        string dotId;
        Vector2 bodyHome;
        readonly Dictionary<string, Sprite[]> anims = new Dictionary<string, Sprite[]>();
        int motions;           // 지금 도는 동작 수 (0이면 아이들)
        bool showingDown;      // 쓰러짐 마지막 장면을 보여 주는 중
        bool shownDowned;      // 화면에 쓰러진 것으로 보이는지 (연출 중에는 규칙 쪽 값보다 늦게 바뀜)
        Material bodyMat;      // 번쩍임 (Resources/FX/UIFlash)
        Coroutine flashing;
        CanvasGroup group;     // 적이 쓰러지면 칸째로 사라지게
        UnitAnim rig;          // 캐릭터 프리팹 (있으면 애니메이터로 움직임)
        Image Img => rig != null ? rig.image : body;

        void Awake()
        {
            defaultSprite = body.sprite;
            if (statusTip != null) statusTip.SetActive(false);
            bodyBasePos = body.rectTransform.anchoredPosition;
            group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            button.onClick.AddListener(() => onClick?.Invoke(this));
        }

        public void Bind(Unit unit, Action<UnitView> click, Action<UnitView, bool> hover = null)
        {
            Unit = unit;
            onClick = click;
            onHover = hover;
            // 손톱 먹은 쥐가 둔갑 · 재둔갑하면 모습을 바로 바꿈 (2026-12-16 정지원: 둔갑해도 쥐 그림 그대로이던 오류)
            string key = unit.UnitId + ":" + unit.Name + ":" + (unit is EnemyUnit dz && dz.Disguise != null ? dz.Disguise.Id : "");
            if (key == boundKey) return; // 판 모습이 새로 와도 같은 캐릭터면 움직임 이어 가기
            boundKey = key;
            anims.Clear();
            showingDown = false;
            var rt = body.rectTransform;
            float s = unit.IsAlly ? allyBodyScale : 1f;
            rt.localScale = new Vector3(unit.IsAlly && allyBodyFlip ? -s : s, s, 1f);
            rt.anchoredPosition = bodyBasePos + (unit.IsAlly ? allyBodyOffset : Vector2.zero);
            PlaceInfo(unit.IsAlly);
            // 도트 그림: Resources/Dot/아이디 (뱀서 천명 도트의 첫 장면). 없으면 색 네모
            string id = unit is AllyUnit al ? al.Def.Id : unit is EnemyUnit en ? (en.Disguise != null ? en.Disguise.Id : en.Def.Id) : null;
            dotId = id;
            bodyHome = rt.anchoredPosition;
            if (bodyMat == null)
            {
                var src = Resources.Load<Material>("FX/UIFlash");
                if (src != null) { bodyMat = new Material(src); body.material = bodyMat; }
            }
            if (rig != null) { Destroy(rig.gameObject); rig = null; }
            body.enabled = true;
            var prefab = id != null ? Resources.Load<UnitAnim>("Units/" + id) : null;
            if (prefab != null)
            {
                // 캐릭터 프리팹: 몸 칸을 꽉 채움. 몸 칸은 움직임 · 크기 · 뒤집기만 맡고 그림은 프리팹이 그림
                // 도트 픽셀 크기를 모두 같게 (2026-12-14 정지원): 칸 128 = 아군 몸 크기, 64칸 몬스터는 절반, 억쇠(256)는 두 배. 발밑(아래)을 맞춤
                rig = Instantiate(prefab, rt);
                var prt = (RectTransform)rig.transform;
                prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
                prt.pivot = new Vector2(0.5f, 0f);
                prt.offsetMin = prt.offsetMax = Vector2.zero;
                float k = rig.cell / 128f * allyBodyScale / s;
                prt.localScale = new Vector3(k, k, 1f);
                body.enabled = false;
                if (bodyMat != null) rig.image.material = bodyMat;
                rig.Play("idle", UnityEngine.Random.value); // 모두 똑같이 움직이지 않게
                idleFrames = null;
                return;
            }
            var dot = id != null ? Resources.Load<Sprite>("Dot/" + id) : null;
            body.sprite = dot != null ? dot : defaultSprite;
            body.preserveAspect = dot != null;
            // 아이들 모션: 뱀서 천명과 같은 속도 (캐릭터 초당 6장, 억쇠 · 어린 억쇠 10장)
            idleFrames = id != null ? Resources.LoadAll<Sprite>("DotIdle/" + id) : null;
            if (idleFrames != null && idleFrames.Length > 1)
            {
                System.Array.Sort(idleFrames, (a, b) => string.CompareOrdinal(a.name, b.name));
                idleFps = unit.IsAlly ? 6f : 10f;
                idleTime = UnityEngine.Random.value * idleFrames.Length / idleFps; // 모두 똑같이 움직이지 않게
                body.sprite = idleFrames[0];
            }
            else idleFrames = null;
        }

        void OnDestroy() { if (bodyMat != null) Destroy(bodyMat); }

        void Update()
        {
            if (motions > 0 || showingDown) return;
            if (shownDowned) { ShowDownPose(); return; }
            if (idleFrames == null || Unit == null) return;
            idleTime += Time.deltaTime;
            body.sprite = idleFrames[(int)(idleTime * idleFps) % idleFrames.Length];
        }

        public void OnPointerEnter(PointerEventData e) => onHover?.Invoke(this, true);
        public void OnPointerExit(PointerEventData e) => onHover?.Invoke(this, false);

        public void Refresh(bool isCurrent, bool selectable)
        {
            var u = Unit;
            nameText.text = u.Name;
            if (rig == null && body.sprite == defaultSprite)
                body.color = u.Downed ? downedColor : (u.IsAlly ? allyColor : enemyColor);
            else if (u.Downed) { if (motions == 0) ShowDownPose(); }
            else if (showingDown) StandUp();
            else Img.color = Color.white;
            shownDowned = u.Downed;
            hpFill.fillAmount = u.MaxHp == 0 ? 0 : (float)u.Hp / u.MaxHp;
            hpText.text = u.Downed ? Texts.T("unit.01") : $"{u.Hp} / {u.MaxHp}";

            // 상태 아이콘: 있는 것만 켜고 숫자를 붙임 (나쁜 상태이상이 생기면 여기 아이콘을 더함)
            SetStatus(0, u.Block > 0, u.Block.ToString());
            SetStatus(1, u.Shield > 0, u.Shield.ToString());
            SetStatus(2, u.AttackPower != 0, u.AttackPower.ToString());
            SetStatus(3, u.SpellPower != 0, u.SpellPower.ToString());
            // 반격 · 도발은 효과 아이콘으로 (2026-12-19: 반격은 효과, 버티기 삭제, 대신 맞기 → 도발)
            SetStatus(4, false, ""); SetStatus(5, false, ""); SetStatus(6, false, "");
            SetFxIcons(u);
            if (shownTip >= 0) ShowStatusTip(shownTip); // 보는 중에 값이 바뀌면 글도 바꿈

            if (u is AllyUnit a)
            {
                // 덱 · 버림 · 손패 수는 따로 만들 예정 (2026-12-14 정지원). 손패는 아래 카드로 보임
                // 궁극기 게이지: 머리 위 막대 (2026-12-19 정지원). 하늘색, 다 차면 금색
                SetUltGauge(a.Ult != null && !a.Downed, a.GaugeMax == 0 ? 0 : (float)a.Gauge / a.GaugeMax, a.GaugeFull);
                infoText.text = "";
                // 이번 차례에 이어 온 장단 소리 (콤보 확인용)
                if (a.Beats.Count > 0 && !a.Downed)
                {
                    var sounds = Mudang.Data.GameData.Db.Sounds;
                    infoText.text += Texts.T("unit.beats", string.Join(" ", a.Beats.Select(b => b >= 0 && b < sounds.Count ? sounds[b].name : "?")));
                }
                SetEnergy(a);
                intentRoot.SetActive(false);
            }
            else if (u is EnemyUnit e)
            {
                SetUltGauge(false, 0, false);
                // 적도 캐릭터처럼 에너지 칸 (2026-12-16 정지원)
                SetEnergyCells(!e.Downed, e.Energy,
                    Math.Min(Core.Battle.Battle.EnemyEnergyMax, e.Energy + Core.Battle.Battle.EnemyEnergyPerTurn * e.ActionsPerRound + e.PendingEnergy),
                    Core.Battle.Battle.EnemyEnergyMax);
                infoText.text = Texts.Tr(Core.Data.Korean.Name(e.Disguise != null ? e.Disguise.Role : e.Def.Class)) + " · "
                                + (e.Row == Core.Data.EnemyRow.Front ? Texts.T("unit.10") : Texts.T("unit.11"))
                                + (e.Disguise != null ? Texts.T("unit.12", e.Disguise.Name) : "")
                                + (e.StolenCoins > 0 ? Texts.T("unit.13", e.StolenCoins) : "")
                                + (e.Phase == 2 ? Texts.T("unit.14") : "")
                                // 심판: 낼 카드를 앞에서부터 중첩 수만큼 보여 줌 (2026-12-19)
                                + (e.Has(Core.Data.Fx.Judge) && e.Planned.Count > 0
                                    ? Texts.T("unit.judge", string.Join(" · ", e.Planned.Take(e.Get(Core.Data.Fx.Judge)).Select(x => Texts.Tr(x.Name)))) : "")
                                + (e.Equipment.Count > 0 ? Texts.T("unit.17", string.Join(" · ", e.Equipment.Select(x => x.Name))) : "");
                if (e.Fled) hpText.text = Texts.T("unit.15");
                // 여러 줄이면 (둔갑 · 장비 등) 줄 수만큼 위로 올려 이름과 안 겹치게
                int lines = infoText.text.Split('\n').Length;
                infoText.rectTransform.anchoredPosition = allyInfoAt + new Vector2(0, (lines - 1) * infoText.fontSize * 1.2f);
                // 머리 위: 누굴 노리는지는 숨기고, 다음 차례에 낼 카드 장수만 (카드 뒷면 + 숫자, 2026-12-16 정지원)
                intentRoot.SetActive(!e.Downed && !e.Fled);
                intentText.text = e.CardsNext.ToString();
            }

            turnMarker.SetActive(isCurrent);
            targetGlow.enabled = selectable;
            button.interactable = selectable;
        }

        [Header("키보드로 고른 대상 (2026-12-16): 빛 색 · 크기")]
        [SerializeField] Color aimedGlow = new Color(1f, 0.82f, 0.25f, 0.6f);
        [SerializeField] float aimedScale = 1.08f;
        Color? glowHome;

        /// <summary>키보드(← →)로 고른 대상: 빛을 금색으로 크게.</summary>
        public void SetAimed(bool on)
        {
            if (targetGlow == null) return;
            if (glowHome == null) glowHome = targetGlow.color;
            targetGlow.color = on ? aimedGlow : glowHome.Value;
            targetGlow.rectTransform.localScale = Vector3.one * (on ? aimedScale : 1f);
            if (on) targetGlow.enabled = true;
        }

        Vector2? infoHome;

        /// <summary>아군: 이름 위 (에너지 칸과 안 겹치게) 한 줄 — 궁극기 게이지 · 장단. 적: 원래 자리 (앞줄 · 뒷줄).</summary>
        void PlaceInfo(bool ally)
        {
            var irt = infoText.rectTransform;
            if (infoHome == null) infoHome = irt.anchoredPosition;
            // 적도 아군처럼 이름 위 (2026-12-16 정지원: 아래는 에너지 칸 · 상태 아이콘과 겹쳐서). 여러 줄이면 위로 늘어남
            irt.anchoredPosition = allyInfoAt;
            infoText.textWrappingMode = TextWrappingModes.NoWrap;
            infoText.overflowMode = TextOverflowModes.Overflow;
        }

        [Header("아군 궁극기 게이지 · 장단 글 자리 (2026-12-16)")]
        [SerializeField] Vector2 allyInfoAt = new Vector2(0, 16);

        void SetUltGauge(bool show, float fill, bool full)
        {
            if (ultGaugeRoot == null) return;
            ultGaugeRoot.SetActive(show);
            if (!show || ultGaugeFill == null) return;
            ultGaugeFill.fillAmount = Mathf.Clamp01(fill);
            ultGaugeFill.color = full ? ultGaugeFullColor : ultGaugeColor;
        }

        /// <summary>에너지 네모 칸: 초록 = 지금, 노랑 = 다음 차례에 더 받는 몫 (최대까지), 회색 = 빈 칸.</summary>
        void SetEnergy(AllyUnit a) =>
            SetEnergyCells(!a.Downed, a.Energy, Math.Min(a.Def.EnergyMax, a.Energy + a.Def.EnergyPerTurn + a.PendingEnergy), a.Def.EnergyMax); // Battle 차례 시작과 같은 계산

        void SetEnergyCells(bool show, int now, int next, int max)
        {
            if (energyRoot == null || energyCells == null) return;
            energyRoot.SetActive(show);
            for (int i = 0; i < energyCells.Length; i++)
            {
                var c = energyCells[i];
                if (c == null) continue;
                c.gameObject.SetActive(i < max);
                c.color = i < now ? energyNow : i < next ? energyNext : energyEmpty;
            }
        }

        void SetStatus(int i, bool on, string value, string tipArg = null)
        {
            statusTips[i] = on ? Texts.T("status." + StatusKeys[i], tipArg ?? value) : null;
            if (statusIcons == null || i >= statusIcons.Length || statusIcons[i] == null) return;
            statusIcons[i].SetActive(on);
            if (on && statusValues != null && i < statusValues.Length && statusValues[i] != null) statusValues[i].text = value;
        }

        /// <summary>버프 · 상태이상 아이콘: 처음 한 번 만들고, 걸린 것만 켠다. 글자 = fxicon.*, 설명 = status.*.</summary>
        void SetFxIcons(Unit u)
        {
            int n = Core.Data.FxInfo.Count;
            if (fxIcons == null) BuildFxIcons();
            for (int i = 0; i < n; i++)
            {
                var f = (Core.Data.Fx)i;
                int v = u.FxVal[i];
                bool on = v > 0 && !u.Downed;
                string key = Core.Data.FxInfo.Key(f);
                string rounds = u.FxRounds[i] > 0 ? Texts.T("status.rounds", u.FxRounds[i]) : "";
                statusTips[StatusKeys.Length + i] = on ? Texts.T("status." + key, v, rounds) : null;
                if (fxIcons == null || fxIcons[i] == null) continue;
                fxIcons[i].SetActive(on);
                if (on && fxValues[i] != null) fxValues[i].text = v.ToString();
            }
        }

        void BuildFxIcons()
        {
            if (statusIcons == null || statusIcons.Length < 5 || statusIcons[4] == null) return;
            var template = statusIcons[4];
            var row = new GameObject("FxIcons", typeof(RectTransform), typeof(GridLayoutGroup));
            var rowRt = (RectTransform)row.transform;
            var srcRt = (RectTransform)template.transform.parent;
            rowRt.SetParent(srcRt.parent, false);
            rowRt.anchorMin = srcRt.anchorMin; rowRt.anchorMax = srcRt.anchorMax; rowRt.pivot = new Vector2(0.5f, 1f);
            rowRt.anchoredPosition = srcRt.anchoredPosition + new Vector2(0, -srcRt.sizeDelta.y / 2 - 2);
            rowRt.sizeDelta = new Vector2(srcRt.sizeDelta.x, 60);
            var grid = row.GetComponent<GridLayoutGroup>();
            var cell = ((RectTransform)template.transform).sizeDelta;
            grid.cellSize = cell; grid.spacing = new Vector2(2, 2);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = Mathf.Max(1, Mathf.FloorToInt((srcRt.sizeDelta.x + 2) / (cell.x + 2)));
            grid.childAlignment = TextAnchor.UpperCenter;

            int n = Core.Data.FxInfo.Count;
            fxIcons = new GameObject[n];
            fxValues = new TMP_Text[n];
            for (int i = 0; i < n; i++)
            {
                var f = (Core.Data.Fx)i;
                var go = Instantiate(template, rowRt, false);
                go.name = "Fx_" + Core.Data.FxInfo.Key(f);
                fxIcons[i] = go;
                var hover = go.GetComponent<StatusIconHover>();
                if (hover != null) hover.Setup(this, StatusKeys.Length + i);
                var value = go.GetComponentInChildren<TMP_Text>(true);
                fxValues[i] = value;
                // 아이콘 그림 대신 색 네모 + 한 글자
                foreach (var img in go.GetComponentsInChildren<Image>(true))
                {
                    if (img.gameObject == go) continue;
                    img.sprite = null;
                    img.color = Core.Data.FxInfo.IsNegative(f) ? fxBad : fxGood;
                    if (value != null)
                    {
                        var letter = Instantiate(value, img.transform, false);
                        letter.name = "Letter";
                        var lrt = letter.rectTransform;
                        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
                        lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
                        letter.alignment = TextAlignmentOptions.Center;
                        letter.enableAutoSizing = true; letter.fontSizeMin = 8; letter.fontSizeMax = 16;
                        letter.color = Color.white;
                        letter.text = Texts.T("fxicon." + Core.Data.FxInfo.Key(f));
                    }
                    break;
                }
                go.SetActive(false);
            }
        }

        /// <summary>효과 아이콘에 마우스를 올렸을 때 (StatusIconHover가 부름).</summary>
        public void ShowStatusTip(int i)
        {
            if (statusTip == null || i < 0 || i >= statusTips.Length || statusTips[i] == null) { HideStatusTip(shownTip); return; }
            shownTip = i;
            statusTipText.text = statusTips[i];
            statusTip.SetActive(true);
        }

        // ================= 연출 (BattleFx가 부름) =================

        public RectTransform Body => body.rectTransform;
        /// <summary>적 쪽을 보는 방향: 아군 +1 (오른쪽), 적 -1.</summary>
        public float Facing => Unit != null && Unit.IsAlly ? 1f : -1f;

        /// <summary>동작 장면 수 (없으면 0). 연출이 맞는 순간을 잡는 데 씀.</summary>
        public int AnimFrames(string key) => rig != null ? rig.Frames(key) : Anim(key)?.Length ?? 0;

        /// <summary>도트 한 픽셀이 화면에서 차지하는 크기 (몸 칸 기준). 이펙트도 같은 픽셀 크기로.</summary>
        public float PixelSize => body.rectTransform.rect.width * allyBodyScale / 128f;

        /// <summary>근거리 공격 이펙트 프리팹 (캐릭터 프리팹에만).</summary>
        public UnitAnim EffectPrefab => rig != null ? rig.effectPrefab : null;

        /// <summary>투사체 그림: 캐릭터 프리팹 → DotAnim/아이디/projectile 순.</summary>
        public Sprite ProjectileSprite => rig != null ? rig.projectile : Anim("projectile")?[0];

        public Sprite[] Anim(string key)
        {
            if (dotId == null || rig != null) return null;
            if (!anims.TryGetValue(key, out var f))
            {
                f = Resources.LoadAll<Sprite>($"DotAnim/{dotId}/{key}");
                Array.Sort(f, (a, b) => string.CompareOrdinal(a.name, b.name));
                anims[key] = f;
            }
            return f.Length > 0 ? f : null;
        }

        /// <summary>동작 한 번 재생. onFrame(번호)로 맞는 순간을 알려 줌. 그림이 없으면 바로 끝.</summary>
        public IEnumerator PlayAnim(string key, float fps, Action<int> onFrame = null, bool hold = false)
        {
            if (rig != null) { yield return RigAnim(key, onFrame, hold); yield break; }
            var f = Anim(key);
            if (f == null) { onFrame?.Invoke(-1); yield break; }
            motions++;
            try
            {
                for (int i = 0; i < f.Length; i++)
                {
                    body.sprite = f[i];
                    onFrame?.Invoke(i);
                    yield return new WaitForSeconds(1f / fps);
                }
            }
            finally { motions--; }
            if (!hold && idleFrames != null && motions == 0) body.sprite = idleFrames[0];
        }

        /// <summary>프리팹 애니메이터로 한 번 재생. 장면 번호는 클립 빠르기로 셈 (애니메이터와 같은 시간).</summary>
        IEnumerator RigAnim(string key, Action<int> onFrame, bool hold)
        {
            int n = rig.Frames(key);
            if (n == 0) { onFrame?.Invoke(-1); yield break; }
            float fps = rig.Fps(key);
            motions++;
            try
            {
                rig.Play(key);
                int last = -1;
                for (float t = 0; ; t += Time.deltaTime)
                {
                    int f = Mathf.Min(n - 1, (int)(t * fps));
                    if (f != last) { last = f; onFrame?.Invoke(f); }
                    if (t >= n / fps) break;
                    yield return null;
                }
            }
            finally { motions--; }
            if (!hold && motions == 0) rig.Play("idle");
        }

        /// <summary>몸을 걸어서 옮김 (걷기 그림을 되풀이). back이면 뒤돌아서 감.</summary>
        public IEnumerator WalkBody(Vector3 worldTo, float seconds, bool back)
        {
            motions++;
            var rt = body.rectTransform;
            var s = rt.localScale;
            if (back) rt.localScale = new Vector3(-s.x, s.y, s.z);
            var walk = Anim("walk");
            if (rig != null) rig.Play("walk");
            Vector3 from = rt.position;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / seconds);
                rt.position = Vector3.Lerp(from, worldTo, k);
                if (walk != null) body.sprite = walk[(int)(t * 14f) % walk.Length];
                yield return null;
            }
            rt.position = worldTo;
            rt.localScale = s;
            motions--;
            if (rig != null && motions == 0) rig.Play("idle");
        }

        public void ReturnHome() => body.rectTransform.anchoredPosition = bodyHome;

        /// <summary>맞음: 하얗게 번쩍 + 뒤로 밀렸다 돌아옴.</summary>
        public IEnumerator Knockback(float pixels, float seconds)
        {
            var rt = body.rectTransform;
            Vector2 home = rt.anchoredPosition;
            Vector2 away = home + new Vector2(-Facing * pixels, 0);
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float k = t / seconds;
                rt.anchoredPosition = Vector2.Lerp(away, home, k * k);
                yield return null;
            }
            rt.anchoredPosition = home;
        }

        public void Flash(Color color, float seconds)
        {
            if (bodyMat == null) return;
            if (flashing != null) StopCoroutine(flashing);
            flashing = StartCoroutine(FlashRoutine(color, seconds));
        }

        IEnumerator FlashRoutine(Color color, float seconds)
        {
            bodyMat.SetColor("_FlashColor", color);
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                bodyMat.SetFloat("_Flash", 1f - t / seconds);
                yield return null;
            }
            bodyMat.SetFloat("_Flash", 0);
            flashing = null;
        }

        /// <summary>연출 중에 체력 막대만 먼저 바꿈 (끝나면 Refresh가 전부 맞춤).</summary>
        public void ShowHp(int hp, bool downed)
        {
            if (Unit == null) return;
            hpFill.fillAmount = Unit.MaxHp == 0 ? 0 : (float)hp / Unit.MaxHp;
            hpText.text = downed ? Texts.T("unit.01") : $"{hp} / {Unit.MaxHp}";
        }

        /// <summary>
        /// 쓰러짐 (2026-12-14 정지원): 아군은 쓰러진 자세로 남고, 적(원귀 · 귀신 · 보스)은 쓰러지는 그림 뒤 칸째로 사라짐.
        /// </summary>
        public IEnumerator Fall()
        {
            motions++; // 동작이 시작되기 전 한 프레임 사이에 Update가 쓰러진 자세(적은 사라짐)를 먼저 보이지 않게
            shownDowned = true;
            try
            {
                yield return PlayAnim("die", 10f, null, hold: true);
                if (Unit != null && !Unit.IsAlly)
                    for (float t = 0; t < 0.35f; t += Time.deltaTime) { group.alpha = 1f - t / 0.35f; yield return null; }
            }
            finally { motions--; }
            ShowDownPose();
        }

        void ShowDownPose()
        {
            if (Unit != null && !Unit.IsAlly)
            {
                group.alpha = 0f;
                group.blocksRaycasts = false;
                showingDown = true;
                return;
            }
            if (rig != null)
            {
                rig.Play("die", 0.999f); // 마지막 장면에 멈춤 (되풀이 안 하는 클립)
                rig.image.color = new Color(0.75f, 0.75f, 0.75f, 1f);
                showingDown = true;
                return;
            }
            var f = Anim("die");
            if (f != null) body.sprite = f[f.Length - 1];
            body.color = f != null ? new Color(0.75f, 0.75f, 0.75f, 1f) : new Color(0.35f, 0.35f, 0.35f, 0.6f);
            showingDown = true;
        }

        public void StandUp()
        {
            shownDowned = false;
            group.alpha = 1f;
            group.blocksRaycasts = true;
            showingDown = false;
            body.color = Color.white;
            if (rig != null) { rig.image.color = Color.white; rig.Play("idle"); }
            if (idleFrames != null) body.sprite = idleFrames[0];
        }

        /// <summary>움직이는 몸이 다른 칸 위로 그려지게 (동작 동안만).</summary>
        public void BringBodyToFront(bool on)
        {
            var cv = body.GetComponent<Canvas>();
            if (on && cv == null) { cv = body.gameObject.AddComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 40; }
            else if (!on && cv != null) Destroy(cv);
        }

        public void HideStatusTip(int i)
        {
            if (i != shownTip || statusTip == null) return;
            shownTip = -1;
            statusTip.SetActive(false);
        }
    }
}
