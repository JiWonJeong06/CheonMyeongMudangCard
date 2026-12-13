using System;
using Mudang.Core.Net;

namespace Mudang.Network
{
    /// <summary>대기실 화면이 쓰는 입구. 혼자 하기 = LocalLobby, 멀티 = LobbySync.</summary>
    public interface ILobby
    {
        LobbyState State { get; }
        int LocalPlayer { get; }
        bool IsHost { get; }
        bool IsMulti { get; }

        /// <summary>상태가 바뀌었을 때 (멀티면 방장이 보낸 새 상태를 받았을 때).</summary>
        event Action Changed;

        /// <summary>요청이 거절됐을 때 이유.</summary>
        event Action<string> Refused;

        void Take(int slot);
        void Release(int slot);
        void Pick(int slot, string characterId);

        /// <summary>내 닉네임 알리기 (비우면 지움).</summary>
        void SetName(string name);

        /// <summary>방장: 저장한 판의 캐릭터로 고정 (null = 풂). 거절되면 이유.</summary>
        string Lock(System.Collections.Generic.IList<string> characters);
    }

    /// <summary>혼자 하기: 처음부터 세 자리를 모두 맡음.</summary>
    public sealed class LocalLobby : ILobby
    {
        public LobbyState State { get; }
        public int LocalPlayer => 0;
        public bool IsHost => true;
        public bool IsMulti => false;
        public event Action Changed;
        public event Action<string> Refused;

        public LocalLobby(LobbyState state)
        {
            State = state;
            for (int i = 0; i < LobbyState.Slots; i++) State.Take(0, i);
        }

        public void Take(int slot) => Do(State.Take(0, slot));
        public void Release(int slot) => Do(State.Release(0, slot));
        public void Pick(int slot, string characterId) => Do(State.Pick(0, slot, characterId));
        public void SetName(string name) { State.SetName(0, name); Changed?.Invoke(); }
        public string Lock(System.Collections.Generic.IList<string> characters) { var e = State.Lock(characters); Changed?.Invoke(); return e; }

        void Do(string error)
        {
            if (error != null) Refused?.Invoke(error);
            Changed?.Invoke();
        }
    }
}
