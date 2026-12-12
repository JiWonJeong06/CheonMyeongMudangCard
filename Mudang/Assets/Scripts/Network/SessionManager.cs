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
            if (subscribed == null) { Say(Texts.T("session.01")); return; }
            subscribed.NetworkConfig.ConnectionApproval = true;
            subscribed.ConnectionApprovalCallback = ApproveConnection;
            subscribed.OnClientConnectedCallback += OnClientConnected;
            subscribed.OnClientDisconnectCallback += OnClientDisconnected;
            subscribed.OnTransportFailure += OnTransportFailure;
            subscribed.OnServerStopped += OnStopped;
            subscribed.OnClientStopped += OnStopped;
        }

        void OnDestroy()
        {
            if (subscribed != null)
            {
                subscribed.ConnectionApprovalCallback = null;
                subscribed.OnClientConnectedCallback -= OnClientConnected;
                subscribed.OnClientDisconnectCallback -= OnClientDisconnected;
                subscribed.OnTransportFailure -= OnTransportFailure;
                subscribed.OnServerStopped -= OnStopped;
                subscribed.OnClientStopped -= OnStopped;
            }
            if (Instance == this) Instance = null;
        }

        // ================= 방 만들기 · 참가 · 나가기 =================

        public async Task HostAsync()
        {
            if (!await BeginAsync()) return;
            try
            {
                // 암호화(DTLS)는 새 방식(WithNetworkOptions)으로 지정
                var options = new SessionOptions { MaxPlayers = MaxPlayers }
                    .WithNetworkOptions(new NetworkOptions { RelayProtocol = RelayProtocol.DTLS })
                    .WithRelayNetwork();
                session = await MultiplayerService.Instance.CreateSessionAsync(options);
                Say(Texts.T("session.02", session.Code));
            }
            catch (Exception e) { Fail(Texts.T("session.03"), e); }
            finally { End(); }
        }

        public async Task JoinAsync(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { Say(Texts.T("session.04")); return; }
            if (!await BeginAsync()) return;
            try
            {
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                Say(Texts.T("session.05", code));
            }
            catch (Exception e) { Fail(Texts.T("session.06"), e); }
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
            Say(Texts.T("session.07"));
        }

        async Task<bool> BeginAsync()
        {
            if (IsBusy || session != null) { Say(Texts.T("session.08")); return false; }
            IsBusy = true;
            Changed?.Invoke();
            try
            {
                await GameServicesBootstrap.Instance.InitializeAsync();
            }
            catch (Exception e)
            {
                Fail(Texts.T("session.09"), e);
                IsBusy = false;
                return false;
            }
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
            if (reason != null) Say(Texts.T("session.10", reason));
        }

        void OnClientConnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer) Say(clientId == NetworkManager.ServerClientId ? Texts.T("session.11") : Texts.T("session.12", nm.ConnectedClientsIds.Count));
            else if (clientId == nm.LocalClientId) Say(Texts.T("session.13"));
        }

        void OnClientDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm.IsServer)
            {
                if (clientId != NetworkManager.ServerClientId) Say(Texts.T("session.14"));
                return;
            }
            // 손님 쪽: 거절당했거나 방장이 나감
            string reason = string.IsNullOrEmpty(nm.DisconnectReason) ? Texts.T("session.15") : nm.DisconnectReason;
            Say(reason);
            _ = LeaveAsync();
        }

        // ================= 끊김 정리 =================

        /// <summary>Relay 연결이 끊김 (Netcode가 알아서 멈춤) → 방을 정리해야 다시 만들 수 있음.</summary>
        void OnTransportFailure() => Say(Texts.T("session.16"));

        /// <summary>Netcode가 멈췄는데 방(세션)이 남아 있으면 정리 (끊김 · 거절 · 방장 나감 모두).</summary>
        void OnStopped(bool wasHost)
        {
            if (session == null) return;
            var s = session;
            session = null;
            _ = LeaveQuietly(s);
            Changed?.Invoke();
        }

        static async Task LeaveQuietly(ISession s)
        {
            try { await s.LeaveAsync(); } catch (Exception e) { Debug.LogWarning("[무당 연결] 방 정리: " + e.Message); }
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
