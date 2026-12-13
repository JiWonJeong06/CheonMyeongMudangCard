using System;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 캐릭터 몸 프리팹 (Resources/Units/아이디). 뱀서 천명 캐릭터 시트를 128 칸으로 자른 스프라이트 + 애니메이터.
    /// 상태: Idle(되풀이) · Walk(되풀이) · Atk · Die. 연출(BattleFx)이 맞는 순간을 잡을 수 있게 장면 수와 빠르기를 같이 둠.
    /// 클립 · 컨트롤러는 Assets/Art/Char/이름/Anim, 이펙트는 effectPrefab(Resources/Units/아이디_Effect).
    /// </summary>
    public class UnitAnim : MonoBehaviour
    {
        [Serializable]
        public struct State
        {
            public string key;     // idle · walk · atk · die · effect
            public string state;   // 애니메이터 상태 이름
            public int frames;
            public float fps;
        }

        [Tooltip("시트 칸 크기 (아군 128, 일반 몬스터 64, 억쇠 256). 도트 픽셀 크기를 모두 같게 보이려고 씀")]
        public int cell = 128;
        public Animator animator;
        public Image image;
        public State[] states;
        [Tooltip("근거리 공격 이펙트 (없으면 비움)")]
        public UnitAnim effectPrefab;
        [Tooltip("원거리 투사체 그림 (없으면 비움)")]
        public Sprite projectile;

        bool Find(string key, out State s)
        {
            if (states != null)
                foreach (var x in states)
                    if (x.key == key) { s = x; return true; }
            s = default;
            return false;
        }

        public int Frames(string key) => Find(key, out var s) ? s.frames : 0;
        public float Fps(string key) => Find(key, out var s) ? s.fps : 10f;
        public float Seconds(string key) => Find(key, out var s) && s.fps > 0 ? s.frames / s.fps : 0f;

        /// <summary>상태를 처음부터(또는 at 지점부터) 재생.</summary>
        public void Play(string key, float at = 0f)
        {
            if (animator != null && Find(key, out var s)) animator.Play(s.state, 0, at);
        }
    }
}
