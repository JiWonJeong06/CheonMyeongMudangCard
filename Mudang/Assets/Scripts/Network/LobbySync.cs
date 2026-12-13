using System;
using System.Linq;
using Mudang.Core.Net;
using Mudang.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Mudang.Network
{
    /// <summary>
    /// 멀티 대기실 맞추기 (타이틀 씬에 놓인 NetworkObject).
    /// 방장만 LobbyState를 바꾸고, 바뀐 상태를 글 하나로 모두에게 보낸다.
    /// 손님은 요청만 보냄 → 방장이 보낸 사람 번호(Netcode가 붙여 줌)로 확인하므로 남의 자리는 못 건드림.
    /// </summary>
    public class LobbySync : NetworkBehaviour, ILobby
    {
        public static LobbySync Instance { get; private set; }

        readonly NetworkVariable<FixedString512Bytes> shared = new NetworkVariable<FixedString512Bytes>();

        string[] characterIds; // 캐릭터 번호 → 아이디 (요청은 번호로 받음)
        public LobbyState State { get; private set; }
        public int LocalPlayer => NetworkManager != null ? (int)NetworkManager.LocalClientId : 0;
        public bool IsMulti => true;
        bool ILobby.IsHost => IsServer;

        public event Action Changed;
        public event Action<string> Refused;

        void Awake()
        {
            characterIds = GameData.Db.Characters.Keys.ToArray();
            State = new LobbyState(characterIds);
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            shared.OnValueChanged += OnShared;
            if (IsServer)
            {
                State = new LobbyState(characterIds);
                foreach (var id in NetworkManager.ConnectedClientsIds) State.AddPlayer(ToPlayer(id));
                State.SetName(LocalPlayer, Nickname.Current);
                NetworkManager.OnClientConnectedCallback += OnConnected;
                NetworkManager.OnClientDisconnectCallback += OnDisconnected;
                Publish();
            }
            else { OnShared(default, shared.Value); SetName(Nickname.Current); }
        }

        public override void OnNetworkDespawn()
        {
            shared.OnValueChanged -= OnShared;
            if (IsServer && NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnConnected;
                NetworkManager.OnClientDisconnectCallback -= OnDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        static int ToPlayer(ulong clientId) => clientId > 1000 ? 1000 : (int)clientId;

        void OnConnected(ulong id) { State.AddPlayer(ToPlayer(id)); Publish(); }
        void OnDisconnected(ulong id) { State.RemovePlayer(ToPlayer(id)); Publish(); }

        void Publish()
        {
            shared.Value = new FixedString512Bytes(State.Encode());
            Changed?.Invoke();
        }

        void OnShared(FixedString512Bytes _, FixedString512Bytes value)
        {
            if (IsServer) return;
            if (!State.TryDecode(value.ToString())) { Debug.LogWarning("[무당 대기실] 이상한 대기실 상태를 받음"); return; }
            Changed?.Invoke();
        }

        /// <summary>방장: 저장한 판의 캐릭터로 고정하거나 풂.</summary>
        public string Lock(System.Collections.Generic.IList<string> characters)
        {
            if (!IsServer) return Texts.T("lobby.30");
            var e = State.Lock(characters);
            if (e == null) Publish();
            return e;
        }

        // ---------- 요청 (누구나) ----------

        public void Take(int slot) => TakeRpc(slot);
        public void Release(int slot) => ReleaseRpc(slot);
        public void Pick(int slot, string characterId) => PickRpc(slot, Array.IndexOf(characterIds, characterId));
        public void SetName(string name) => SetNameRpc(new FixedString64Bytes(LobbyState.CleanName(name) ?? ""));

        [Rpc(SendTo.Server)]
        void SetNameRpc(FixedString64Bytes name, RpcParams p = default)
        {
            State.SetName(ToPlayer(p.Receive.SenderClientId), name.ToString());
            Publish();
        }

        [Rpc(SendTo.Server)]
        void TakeRpc(int slot, RpcParams p = default) => Answer(State.Take(ToPlayer(p.Receive.SenderClientId), slot), p);

        [Rpc(SendTo.Server)]
        void ReleaseRpc(int slot, RpcParams p = default) => Answer(State.Release(ToPlayer(p.Receive.SenderClientId), slot), p);

        [Rpc(SendTo.Server)]
        void PickRpc(int slot, int character, RpcParams p = default)
        {
            string id = character >= 0 && character < characterIds.Length ? characterIds[character] : null;
            Answer(State.Pick(ToPlayer(p.Receive.SenderClientId), slot, id), p);
        }

        void Answer(string error, RpcParams p)
        {
            if (error == null) { Publish(); return; }
            ulong sender = p.Receive.SenderClientId;
            if (sender == NetworkManager.LocalClientId) Refused?.Invoke(error);
            else RefusedRpc(new FixedString128Bytes(error.Length > 40 ? error.Substring(0, 40) : error),
                RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void RefusedRpc(FixedString128Bytes reason, RpcParams p) => Refused?.Invoke(reason.ToString());
    }
}
