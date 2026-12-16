using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 전투 연출: 규칙이 남긴 사건(Battle.Events)을 차례대로 보여 준다. 규칙 결과는 이미 정해져 있고 이건 보기만.
    /// - 근거리: 걸어가서 공격 동작 → 맞음 → 제자리로 / 원거리: 제자리 공격 동작 + 투사체
    /// - 맞음: 하얀 번쩍임 · 넉백 · 피해 숫자(제목 글꼴) · 튀는 조각, 히트스톱, 큰 피해 · 쓰러짐은 화면 흔들림
    /// - 공격이 아닌 카드: 제자리 동작 + 대상이 빛나고 숫자 (회복 초록, 방어 파랑 …)
    /// 숫자 · 시간 값은 Inspector에서 조절.
    /// </summary>
    public class BattleFx : MonoBehaviour
    {
        [Header("연결")]
        [Tooltip("숫자 · 투사체 · 조각이 그려지는 맨 위 층 (화면 전체 크기)")]
        [SerializeField] RectTransform fxLayer;
        [Tooltip("흔들 대상 (캐릭터 · 적 자리의 부모)")]
        [SerializeField] RectTransform shakeRoot;
        [SerializeField] TMP_FontAsset numberFont;   // 제목용 글꼴 (함렛)
        [Header("전투 시작 글자")]
        [SerializeField] float introSeconds = 1.3f;
        [SerializeField] float introPause = 0.3f;     // 글자가 사라진 뒤 첫 행동까지
        [SerializeField] float introSize = 96f;
        [SerializeField] Color introColor = new Color(1f, 0.92f, 0.75f);
        [SerializeField] Sprite orbSprite;            // 투사체 그림이 없는 원거리 공격

        [Header("빠르기 (초)")]
        [SerializeField] float walkTime = 0.22f;
        [SerializeField] float returnTime = 0.2f;
        [SerializeField] float attackFps = 16f;
        [SerializeField] float effectFps = 20f;         // 베기 이펙트
        [SerializeField] float projectileSpeed = 2200f; // 화면 점 / 초
        [SerializeField] float multiHitGap = 0.1f;
        [SerializeField] float afterActPause = 0.12f;

        [Header("타격감")]
        [SerializeField] float hitStop = 0.06f;
        [SerializeField] float knockback = 18f;
        [SerializeField] float knockbackTime = 0.16f;
        [SerializeField] int bigHit = 10;              // 이 피해 이상이면 화면 흔들림
        [SerializeField] float shakePixels = 10f;
        [SerializeField] float shakeTime = 0.18f;
        [SerializeField] float meleeGap = 110f;        // 근거리 공격 때 대상 앞에 멈추는 거리

        [Header("숫자")]
        [SerializeField] float damageSize = 64f;
        [SerializeField] float smallSize = 34f;
        [SerializeField] Color damageColor = Color.white;
        [SerializeField] Color blockedColor = new Color(0.6f, 0.75f, 1f);
        [SerializeField] Color healColor = new Color(0.45f, 1f, 0.5f);
        [SerializeField] Color buffColor = new Color(1f, 0.85f, 0.35f);
        [SerializeField] Color guardColor = new Color(0.45f, 0.7f, 1f);

        Func<int, UnitView> find;
        Vector2 shakeHome;
        Coroutine shaking;

        void Awake() { if (shakeRoot != null) shakeHome = shakeRoot.anchoredPosition; }

        /// <summary>사건 묶음을 차례대로 보여 줌. find: UnitId → 화면 칸 (없으면 null).</summary>
        public IEnumerator Play(List<BattleEvent> events, Func<int, UnitView> findView)
        {
            find = findView;
            int i = 0;
            while (i < events.Count)
            {
                var e = events[i];
                if (e.Kind == BattleEventType.Act)
                {
                    int j = i + 1;
                    while (j < events.Count && events[j].Kind != BattleEventType.Act) j++;
                    yield return PlayAct(e, events.GetRange(i + 1, j - i - 1));
                    i = j;
                    yield return new WaitForSeconds(afterActPause);
                }
                else
                {
                    Apply(e, true);
                    i++;
                    yield return new WaitForSeconds(0.08f);
                }
            }
        }

        // ================= 행동 하나 =================

        IEnumerator PlayAct(BattleEvent act, List<BattleEvent> group)
        {
            var actor = find(act.Actor);
            var hits = group.Where(g => g.Kind == BattleEventType.Hit && g.Actor == act.Actor).ToList();
            var rest = group.Where(g => !hits.Contains(g)).ToList();   // 반격 · 좋은 효과 · 회복
            if (actor == null) { foreach (var g in group) Apply(g, true); yield break; }

            if (act.Attack && hits.Count > 0)
            {
                if ((AttackRange)act.Range == AttackRange.Melee) yield return Melee(actor, hits);
                else yield return Ranged(actor, hits);
            }
            else
            {
                // 공격이 아닌 카드 · 행동: 제자리 동작, 동작 중간에 대상이 빛남
                bool done = false;
                int frames = actor.AnimFrames("atk");
                int impact = frames > 0 ? frames / 2 : -1;
                var now = rest.ToList();
                rest.Clear();
                bool shown = false;
                StartCoroutine(Run(actor.PlayAnim("atk", attackFps, f =>
                {
                    if (shown || !(f >= impact || f < 0)) return;
                    shown = true;
                    StartCoroutine(ApplyAll(now));
                }), () => done = true));
                yield return new WaitUntil(() => done && shown);
            }
            foreach (var g in rest) { Apply(g, true); yield return new WaitForSeconds(0.06f); }
        }

        IEnumerator Melee(UnitView actor, List<BattleEvent> hits)
        {
            var first = find(hits[0].Target);
            var body = actor.Body;
            actor.BringBodyToFront(true);
            Vector3 home = body.position;
            if (first != null)
            {
                // 대상 칸의 몸 앞 (공격하는 쪽에서 보이는 면)
                var targetRoot = (RectTransform)first.transform;
                Vector3 dest = targetRoot.TransformPoint(new Vector3(-actor.Facing * meleeGap, 0, 0));
                dest.y = home.y;
                yield return actor.WalkBody(dest, walkTime, back: false);
            }
            yield return Strike(actor, hits);
            if (first != null) yield return actor.WalkBody(home, returnTime, back: true);
            actor.ReturnHome();
            actor.BringBodyToFront(false);
        }

        /// <summary>공격 동작 한 번, 맞는 순간에 피해를 차례대로 보임.</summary>
        IEnumerator Strike(UnitView actor, List<BattleEvent> hits)
        {
            int frames = actor.AnimFrames("atk");
            int impact = frames > 0 ? Mathf.Max(0, (int)(frames * 0.6f)) : -1;
            bool hitShown = false, animDone = false;
            StartCoroutine(Run(actor.PlayAnim("atk", attackFps, f =>
            {
                if (!hitShown && (f >= impact || f < 0))
                {
                    hitShown = true;
                    foreach (var id in hits.Select(h => h.Target).Distinct()) SlashEffect(actor, find(id));
                    StartCoroutine(ApplyHits(hits));
                }
            }), () => animDone = true));
            yield return new WaitUntil(() => animDone && hitShown);
            yield return new WaitForSeconds(multiHitGap * Mathf.Max(0, hits.Count - 1));
        }

        /// <summary>근거리 공격 이펙트 (뱀서 EFFECT · 보스 ATK_FX). 대상 몸 위에 공격 방향으로 한 번.</summary>
        void SlashEffect(UnitView actor, UnitView target)
        {
            if (actor.EffectPrefab != null && target != null && fxLayer != null)
            {
                // 캐릭터 이펙트 프리팹 (애니메이터가 한 번 재생, 끝나면 지움). 크기는 몸과 같은 128 칸 비율
                var fx = Instantiate(actor.EffectPrefab, fxLayer);
                var frt = (RectTransform)fx.transform;
                frt.sizeDelta = Vector2.one * fx.cell * actor.PixelSize;
                frt.position = target.Body.position;
                frt.localScale = new Vector3(actor.Facing > 0 ? -1 : 1, 1, 1); // 도트는 왼쪽을 보고 그려짐
                fx.Play("effect");
                Destroy(fx.gameObject, fx.Seconds("effect") + 0.05f);
                return;
            }
            var frames = actor.Anim("effect");
            if (frames == null || target == null || fxLayer == null) return;
            var go = new GameObject("Slash", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(fxLayer, false);
            var body = actor.Body;
            float s = Mathf.Abs(body.localScale.y);
            rt.sizeDelta = body.rect.size * s;
            rt.position = target.Body.position;
            rt.localScale = new Vector3(actor.Facing > 0 ? -1 : 1, 1, 1); // 도트는 왼쪽을 보고 그려짐
            var img = go.GetComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            StartCoroutine(EffectRoutine(img, frames));
        }

        IEnumerator EffectRoutine(Image img, Sprite[] frames)
        {
            foreach (var f in frames)
            {
                img.sprite = f;
                yield return new WaitForSeconds(1f / effectFps);
            }
            Destroy(img.gameObject);
        }

        IEnumerator ApplyHits(List<BattleEvent> hits)
        {
            // 같은 순간에 여러 대상(전체 공격)은 한꺼번에, 같은 대상 여러 번은 조금씩 띄어서
            var seen = new HashSet<int>();
            bool stop = true;
            foreach (var h in hits)
            {
                if (seen.Contains(h.Target)) yield return new WaitForSeconds(multiHitGap);
                seen.Add(h.Target);
                Apply(h, stop);
                stop = false;
            }
        }

        IEnumerator ApplyAll(List<BattleEvent> list)
        {
            foreach (var g in list) { Apply(g, true); yield return new WaitForSeconds(0.06f); }
        }

        IEnumerator Ranged(UnitView actor, List<BattleEvent> hits)
        {
            int frames = actor.AnimFrames("atk");
            int release = frames > 0 ? Mathf.Max(0, (int)(frames * 0.65f)) : -1;
            bool fired = false, animDone = false;
            int flying = 0;
            StartCoroutine(Run(actor.PlayAnim("atk", attackFps, f =>
            {
                if (fired || !(f >= release || f < 0)) return;
                fired = true;
                // 대상마다 투사체 하나. 같은 대상 여러 번이면 조금씩 늦게 쏨
                var counts = new Dictionary<int, int>();
                foreach (var h in hits)
                {
                    counts.TryGetValue(h.Target, out int n);
                    counts[h.Target] = n + 1;
                    flying++;
                    StartCoroutine(Run(Projectile(actor, h, n * multiHitGap), () => flying--));
                }
            }), () => animDone = true));
            yield return new WaitUntil(() => animDone && fired && flying == 0);
        }

        IEnumerator Projectile(UnitView actor, BattleEvent hit, float delay)
        {
            if (delay > 0) yield return new WaitForSeconds(delay);
            var target = find(hit.Target);
            if (target == null || fxLayer == null) { Apply(hit, true); yield break; }
            var go = new GameObject("Projectile", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(fxLayer, false);
            var img = go.GetComponent<Image>();
            var own = actor.ProjectileSprite;
            img.sprite = own != null ? own : orbSprite;
            img.raycastTarget = false;
            img.preserveAspect = true;
            float size = own != null ? 96f : 40f;
            rt.sizeDelta = new Vector2(size, size);
            // 도트는 왼쪽을 보고 그려져 있음 → 오른쪽으로 날아가면 뒤집기
            Vector3 from = actor.Body.position, to = target.Body.position;
            rt.localScale = new Vector3(to.x > from.x ? -1 : 1, 1, 1);
            float dist = Vector2.Distance(fxLayer.InverseTransformPoint(from), fxLayer.InverseTransformPoint(to));
            float time = Mathf.Max(0.12f, dist / projectileSpeed);
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                var p = Vector3.Lerp(from, to, k);
                p += fxLayer.TransformVector(new Vector3(0, Mathf.Sin(k * Mathf.PI) * 30f, 0)); // 살짝 포물선
                rt.position = p;
                yield return null;
            }
            Destroy(go);
            Apply(hit, true);
        }

        // ================= 사건 하나 보이기 =================

        void Apply(BattleEvent e, bool allowStop)
        {
            var v = find(e.Target);
            if (v == null) return;
            switch (e.Kind)
            {
                case BattleEventType.Hit:
                    v.ShowHp(e.HpAfter, e.Killed);
                    if (e.Amount > 0)
                    {
                        v.Flash(Color.white, 0.18f);
                        StartCoroutine(v.Knockback(knockback, knockbackTime));
                        if (Mudang.Run.GameSettings.DamageNumbers) Number(v, e.Amount.ToString(), damageColor, damageSize, true);
                        Sparks(v, e.Killed ? 22 : 12, new Color(1f, 0.95f, 0.8f), new Color(0.95f, 0.25f, 0.2f));
                        // 설정 「화면 흔들림」을 끄면 타격 멈춤 · 흔들림 없음 (2026-12-16)
                        if (allowStop && Mudang.Run.GameSettings.ScreenShake) StartCoroutine(HitStop());
                        if ((e.Amount >= bigHit || e.Killed) && Mudang.Run.GameSettings.ScreenShake) Shake();
                    }
                    else if (e.Blocked > 0)
                    {
                        v.Flash(blockedColor, 0.15f);
                        if (Mudang.Run.GameSettings.DamageNumbers) Number(v, Texts.T("fx.blocked", e.Blocked), blockedColor, smallSize, false);
                        Sparks(v, 8, blockedColor, Color.white);
                    }
                    if (e.Killed) StartCoroutine(v.Fall());
                    break;
                case BattleEventType.Heal:
                    v.ShowHp(e.HpAfter, false);
                    v.Flash(healColor, 0.3f);
                    if (Mudang.Run.GameSettings.DamageNumbers) Number(v, "+" + e.Amount, healColor, smallSize + 6, false);
                    Sparks(v, 10, healColor, Color.white, upward: true);
                    break;
                case BattleEventType.Buff:
                {
                    if (e.Text == "combo")
                    {
                        var combos = Mudang.Data.GameData.Db.Combos;
                        string name = e.Amount >= 0 && e.Amount < combos.Count ? combos[e.Amount].Name : "";
                        var gold = new Color(1f, 0.82f, 0.3f);
                        v.Flash(gold, 0.35f);
                        Number(v, Texts.T("fx.combo", name), gold, smallSize + 8, false);
                        Sparks(v, 14, gold, Color.white, upward: true);
                        break;
                    }
                    bool down = e.Text == "energy_down" || e.Text == "sealed"
                                || (Core.Data.FxInfo.TryParse(e.Text, out var fxKind) && Core.Data.FxInfo.IsNegative(fxKind));
                    var c = down ? new Color(0.75f, 0.45f, 0.9f) : (e.Text == "block" || e.Text == "shield" || e.Text == "cover") ? guardColor : buffColor;
                    v.Flash(c, 0.3f);
                    Number(v, Texts.T("fx." + e.Text, e.Amount), c, smallSize, false);
                    Sparks(v, 8, c, Color.white, upward: !down);
                    break;
                }
                case BattleEventType.Revive:
                    v.StandUp();
                    v.ShowHp(e.HpAfter, false);
                    v.Flash(buffColor, 0.4f);
                    Number(v, Texts.T("fx.revive"), buffColor, smallSize + 6, false);
                    Sparks(v, 16, buffColor, Color.white, upward: true);
                    break;
            }
        }

        // ================= 타격감 =================

        IEnumerator HitStop()
        {
            if (hitStop <= 0 || Time.timeScale == 0) yield break;
            Time.timeScale = 0f;
            yield return new WaitForSecondsRealtime(hitStop);
            Time.timeScale = 1f;
        }

        void OnDisable() { Time.timeScale = 1f; if (shakeRoot != null) shakeRoot.anchoredPosition = shakeHome; }

        void Shake()
        {
            if (shakeRoot == null) return;
            if (shaking != null) StopCoroutine(shaking);
            shaking = StartCoroutine(ShakeRoutine());
        }

        IEnumerator ShakeRoutine()
        {
            for (float t = 0; t < shakeTime; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / shakeTime;
                shakeRoot.anchoredPosition = shakeHome + UnityEngine.Random.insideUnitCircle * shakePixels * k;
                yield return null;
            }
            shakeRoot.anchoredPosition = shakeHome;
            shaking = null;
        }

        /// <summary>
        /// 전투 시작 글자 (2026-12-14 정지원: 들어오자마자 적이 때리지 않게). 가운데 큰 글자가 띠와 함께 나타났다 사라짐.
        /// </summary>
        public IEnumerator Intro(string text)
        {
            if (fxLayer == null) yield break;
            var go = new GameObject("FxIntro", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(fxLayer, false);
            rt.anchorMin = new Vector2(0, 0.5f); rt.anchorMax = new Vector2(1, 0.5f);
            rt.sizeDelta = new Vector2(0, 150); rt.anchoredPosition = new Vector2(0, 60);
            var band = go.GetComponent<UnityEngine.UI.Image>();
            band.raycastTarget = false;
            var shadow = MakeText(rt, text, new Color(0, 0, 0, 0.85f), introSize, new Vector2(5, -5));
            var main = MakeText(rt, text, introColor, introSize, Vector2.zero);
            for (float t = 0; t < introSeconds; t += Time.deltaTime)
            {
                float k = t / introSeconds;
                float a = k < 0.15f ? k / 0.15f : k > 0.8f ? 1f - (k - 0.8f) / 0.2f : 1f;
                band.color = new Color(0, 0, 0, 0.55f * a);
                main.alpha = a; shadow.alpha = a * 0.85f;
                float s = k < 0.15f ? Mathf.Lerp(1.3f, 1f, k / 0.15f) : 1f;
                main.rectTransform.localScale = shadow.rectTransform.localScale = new Vector3(s, s, 1);
                yield return null;
            }
            Destroy(go);
            yield return new WaitForSeconds(introPause);
        }

        /// <summary>떠오르는 숫자 · 글. big이면 크게 튀어 올랐다 작아짐.</summary>
        void Number(UnitView v, string text, Color color, float size, bool big)
        {
            if (fxLayer == null) return;
            var go = new GameObject("FxNumber", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(fxLayer, false);
            rt.sizeDelta = new Vector2(400, 120);
            rt.position = v.Body.position;
            rt.anchoredPosition += new Vector2(UnityEngine.Random.Range(-24f, 24f), 50f);
            var shadow = MakeText(rt, text, new Color(0, 0, 0, 0.85f), size, new Vector2(4, -4));
            var main = MakeText(rt, text, color, size, Vector2.zero);
            StartCoroutine(NumberRoutine(rt, main, shadow, big));
        }

        TMP_Text MakeText(RectTransform parent, string text, Color color, float size, Vector2 offset)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = offset; rt.offsetMax = offset;
            var t = go.GetComponent<TextMeshProUGUI>();
            if (numberFont != null) t.font = numberFont;
            t.text = text; t.color = color; t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        IEnumerator NumberRoutine(RectTransform rt, TMP_Text main, TMP_Text shadow, bool big)
        {
            Vector2 start = rt.anchoredPosition;
            const float life = 0.85f;
            for (float t = 0; t < life; t += Time.deltaTime)
            {
                float k = t / life;
                float pop = big ? (k < 0.12f ? Mathf.Lerp(0.4f, 1.5f, k / 0.12f) : Mathf.Lerp(1.5f, 1f, Mathf.Clamp01((k - 0.12f) / 0.15f))) : 1f;
                rt.localScale = Vector3.one * pop;
                rt.anchoredPosition = start + new Vector2(0, 70f * (1f - (1f - k) * (1f - k)));
                float a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
                main.alpha = a; shadow.alpha = a * 0.85f;
                yield return null;
            }
            Destroy(rt.gameObject);
        }

        /// <summary>네모 조각 (도트 느낌) 튀기기.</summary>
        void Sparks(UnitView v, int count, Color a, Color b, bool upward = false)
        {
            if (fxLayer == null) return;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Spark", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(fxLayer, false);
                float s = UnityEngine.Random.Range(6f, 14f);
                rt.sizeDelta = new Vector2(s, s);
                rt.position = v.Body.position;
                var img = go.GetComponent<Image>();
                img.color = Color.Lerp(a, b, UnityEngine.Random.value);
                img.raycastTarget = false;
                Vector2 dir = upward
                    ? new Vector2(UnityEngine.Random.Range(-0.6f, 0.6f), UnityEngine.Random.Range(0.6f, 1.2f))
                    : UnityEngine.Random.insideUnitCircle.normalized + new Vector2(0, 0.4f);
                StartCoroutine(SparkRoutine(rt, img, dir * UnityEngine.Random.Range(250f, 650f), upward));
            }
        }

        IEnumerator SparkRoutine(RectTransform rt, Image img, Vector2 vel, bool floaty)
        {
            float life = UnityEngine.Random.Range(0.35f, 0.6f);
            float gravity = floaty ? -200f : 1600f;
            Color c = img.color;
            for (float t = 0; t < life; t += Time.deltaTime)
            {
                vel.y -= gravity * Time.deltaTime;
                rt.anchoredPosition += vel * Time.deltaTime;
                c.a = 1f - t / life;
                img.color = c;
                yield return null;
            }
            Destroy(rt.gameObject);
        }

        static IEnumerator Run(IEnumerator routine, Action done)
        {
            yield return routine;
            done?.Invoke();
        }
    }
}
