using Mudang.Core.Net;
using UnityEngine;

namespace Mudang.Network
{
    /// <summary>내 닉네임 (이 PC에 저장). 멀티 대기실에서 다른 사람에게 보임.</summary>
    public static class Nickname
    {
        const string Key = "mudang.nickname";

        public static string Current => LobbyState.CleanName(PlayerPrefs.GetString(Key, "")) ?? "";

        public static void Save(string name)
        {
            PlayerPrefs.SetString(Key, LobbyState.CleanName(name) ?? "");
            PlayerPrefs.Save();
        }
    }
}
