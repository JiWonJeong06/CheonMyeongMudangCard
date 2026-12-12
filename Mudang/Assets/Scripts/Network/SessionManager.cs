using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Mudang.Core.Net;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Mudang.Network
{
    /// <summary>
    /// 방 만들기 / 초대 코드로 참가 / 나가기. 뱀서 천명 방식 그대로 Session API 사용:
    /// WithRelayNetwork를 쓰면 Unity가 Lobby + Relay를 묶어 처리하고 NetworkManager를 방장 / 손님으로 알아서 시작한다.
    ///
    /// 이번에 새로 넣은 것 (보안 체크리스트):
    /// - Relay 연결 암호화(DTLS)를 명시
    /// - 접속할 때 버전 확인: 손님이 보낸 버전이 방장과 다르면 이유와 함께 거절
    /// </summary>
    public class SessionManager : MonoBehaviour
    {
        public const int MaxPlayers = 3;

        public static SessionManager Instance { get; private set; }

        public string JoinCode => session?.Code;
        public bool IsBusy { get; private set; }
        public bool InSession => session != null;
        public bool IsHost => session != null && session.IsHost;
        public int PlayerCount => session?.PlayerCount ?? 0;

        /// <summary>화면에 보여 줄 진행 기록 (최근 것이 아래).</summary>
        public readonly List<string> Messages = new List<string>();
        public event Action Changed;

        ISession session;
        NetworkManager subscribed;

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[무당] SessionManager가 두 개 있음");
            Instance = this;
        }

        void Start()
        {
            subscribed = NetworkManager.Singleton;
            if (subscribed == null) { Say("NetworkManager가 씬에 없음"); return; }
            subscribed.NetworkConfig.ConnectionApproval = true;
            subscribed.ConnectionApprovalCallback = ApproveConnection;
            subscribed.OnClientConnectedCallback += OnClientConnected;
            subscribed.OnClientDisconnectCallback += OnClientDisconnected;
        }

        void OnDestroy()
        {
            if (subscribed != null)
            {
                subscribed.ConnectionApprovalCallback = null;
                subscribed.OnClientConnectedCallback -= OnClientConnected;
                subscribed.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        // ================= 방 만들기 · 참가 · 나가기 =================

        public async Task HostAsync()
        {
            if (!await BeginAsync()) return;
            try
            {
                var options = new SessionOptions { MaxPlayers = MaxPlayers }
                    .WithRelayNetwork(new RelayNetworkOptions(RelayProtocol.DTLS));
                session = await MultiplayerService.Instance.CreateSessionAsync(options);
                Say($"방을 만들었어요. 초대 코드: {session.Code}");
            }
            catch (Exception e) { Fail("방 만들기 실패", e); }
            finally { End(); }
        }

        public async Task JoinAsync(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { Say("초대 코드를 입력해 주세요."); return; }
            if (!await BeginAsync()) return;
            try
            {
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                Say($"방에 들어가는 중… (코드 {code})");
            }
            catch (Exception e) { Fail("참가 실패", e); }
            finally { End(); }
        }

        public async Task LeaveAsync()
        {
            var s = session;
            session = null;
            if (s != null)
            {
                try { await s.LeaveAsync(); } catch (Exception e) { Debug.LogWarning(e); }
            }
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.Shutdown();
            Say("방에서 나왔어요.");
        }

        async Task<bool> BeginAsync()
        {
            if (IsBusy || session != null) { Say("이미 방에 있거나 처리 중이에요."); return false; }
            IsBusy = true;
            Changed?.Invoke();
            try
            {
                await GameServicesBootstrap.Instance.InitializeAsync();
            }
            catch (Exception e)
            {
                Fail("온라인 서비스 연결 실패 (Project Settings → Services 연결을 확인해 주세요)", e);
                IsBusy = false;
                return false;
            }
            // 판 모습(압축)이 한 번에 갈 수 있게 (기본 6KB)
            var transport = NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            if (transport != null) transport.MaxPayloadSize = 256 * 1024;
            // 손님 · 방장 모두 내 버전을 실어 보냄
            NetworkManager.Singleton.NetworkConfig.ConnectionData =
                Encoding.UTF8.GetBytes(NetVersion.BuildPayload(Application.version));
            return true;
        }

        void End() { IsBusy = false; Changed?.Invoke(); }

        // ================= 접속 확인 (방장) =================

        void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            string payload = request.Payload == null ? "" : Encoding.UTF8.GetString(request.Payload);
            string reason = NetVersion.Check(payload, Application.version);
            response.Approved = reason == null;
            response.Reason = reason;
            response.CreatePlayerObject = false;
            if (reason != null) Say($"접속 거절: {reason}");
        }

        void OnClientConnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer) Say(clientId == NetworkManager.ServerClientId ? "방장으로 시작했어요." : $"손님이 들어왔어요. (지금 {nm.ConnectedClientsIds.Count}명)");
            else if (clientId == nm.LocalClientId) Say("방에 들어왔어요. 버전 확인 통과.");
        }

        void OnClientDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer)
            {
                if (clientId != NetworkManager.ServerClientId) Say("손님이 나갔어요.");
                return;
            }
            // 손님 쪽: 거절당했거나 방장이 나감
            string reason = string.IsNullOrEmpty(nm.DisconnectReason) ? "방장과 연결이 끊겼어요." : nm.DisconnectReason;
            Say(reason);
            _ = LeaveAsync();
        }

        // ================= 기록 =================

        void Say(string message)
        {
            Debug.Log("[무당 연결] " + message);
            Messages.Add(message);
            if (Messages.Count > 12) Messages.RemoveAt(0);
            Changed?.Invoke();
        }

        void Fail(string what, Exception e)
        {
            Debug.LogException(e);
            Say($"{what}: {e.Message}");
            session = null;
        }

        async void OnApplicationQuit()
        {
            if (session == null) return;
            try { await session.LeaveAsync(); } catch { }
            session = null;
        }
    }
}
