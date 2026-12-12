using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;

namespace Mudang.Network
{
    /// <summary>
    /// Unity 온라인 서비스(UGS) 시작 + 익명 로그인. 방 만들기 · 참가 전에 반드시 끝나 있어야 한다.
    /// 뱀서 천명 GameServicesBootstrap을 옮겨 온 것.
    ///
    /// 미리 해 둘 것 (코드로 못 함):
    /// 1) Unity 에디터 Edit → Project Settings → Services에서 Unity 계정 로그인 + 이 프로젝트를 Unity Cloud 프로젝트에 연결
    /// 2) cloud.unity.com에서 그 프로젝트의 Relay · Lobby 켜기
    ///
    /// 한 PC에서 빌드 창 두 개로 시험할 때: 익명 로그인은 PC에 저장돼서 두 창이 같은 사람이 되므로,
    /// 먼저 뜬 창 = 기본 프로필, 다음 창 = player2 … 로 따로 로그인한다. 실행 인자 -ugsProfile 이름 으로도 정할 수 있다.
    /// </summary>
    public class GameServicesBootstrap : MonoBehaviour
    {
        const int MaxLocalInstances = 4;
        static Mutex instanceMutex; // 창이 살아 있는 동안 들고 있어야 함

        public static GameServicesBootstrap Instance { get; private set; }
        public bool IsReady { get; private set; }
        public string PlayerId => IsReady ? AuthenticationService.Instance.PlayerId : null;

        Task initializeTask;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            // 창이 포커스를 잃어도 계속 돌아야 방장 창이 멈춰 손님 연결이 끊기지 않음
            Application.runInBackground = true;
        }

        /// <summary>여러 곳에서 불러도 한 번만 시작한다.</summary>
        public Task InitializeAsync() => initializeTask ??= InitializeInternalAsync();

        async Task InitializeInternalAsync()
        {
            string profile = ResolveProfile();
            if (string.IsNullOrEmpty(profile)) await UnityServices.InitializeAsync();
            else await UnityServices.InitializeAsync(new InitializationOptions().SetProfile(profile));

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            IsReady = true;
            Debug.Log($"[무당] 온라인 서비스 준비됨. PlayerId {AuthenticationService.Instance.PlayerId} (프로필 {(string.IsNullOrEmpty(profile) ? "기본" : profile)})");
        }

        /// <summary>null = 기본 프로필.</summary>
        static string ResolveProfile()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], "-ugsProfile", StringComparison.OrdinalIgnoreCase)) return args[i + 1];
#if UNITY_EDITOR
            return null;
#else
            for (int slot = 1; slot <= MaxLocalInstances; slot++)
            {
                var mutex = new Mutex(true, "Mudang.UGS.LocalInstance." + slot, out bool createdNew);
                if (createdNew)
                {
                    instanceMutex = mutex;
                    return slot == 1 ? null : "player" + slot;
                }
                mutex.Dispose();
            }
            return "player" + UnityEngine.Random.Range(100, 1000);
#endif
        }
    }
}
