using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Mudang.Core.Run;
using Mudang.Run;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Mudang.Network
{
    /// <summary>
    /// 멀티 판 주고받기 (방장이 판을 시작할 때 만들어 씬이 바뀌어도 남음).
    /// 방장 → 손님: 바뀔 때마다 판 모습 전체(압축). 손님 → 방장: 명령 숫자만.
    /// 방장은 Netcode가 붙여 주는 보낸 사람 번호로 확인하므로 남의 캐릭터는 조작할 수 없다.
    /// </summary>
    public class RunNet : NetworkBehaviour
    {
        public static RunNet Instance { get; private set; }

        /// <summary>NetBootstrap이 넣어 줌 (Netcode에 등록된 프리팹).</summary>
        public static GameObject Prefab;

        const int MaxViewBytes = 1024 * 1024;

        public static void SpawnForHost()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || Prefab == null) { Debug.LogError("[무당 멀티] RunNet을 만들 수 없음"); return; }
            var go = Instantiate(Prefab);
            go.GetComponent<NetworkObject>().Spawn(destroyWithScene: false);
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (IsServer)
            {
                NetworkManager.OnClientDisconnectCallback += OnClientLeft;
                RunSession.Host?.PlayerJoined(RunHost.HostPlayer, GameServicesBootstrap.Instance?.PlayerId ?? "");
            }
            else HelloRpc(new FixedString128Bytes(GameServicesBootstrap.Instance?.PlayerId ?? ""));
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= OnClientLeft;
            if (Instance == this) Instance = null;
            // 일부러 나간 게 아니면 (끊김 · 방장 나감) 타이틀로
            if (RunSession.IsMulti) RunSession.ConnectionLost(IsServer);
        }

        static int ToPlayer(ulong id) => id > 1000 ? 1000 : (int)id;

        void OnClientLeft(ulong id)
        {
            if (id == NetworkManager.ServerClientId) return;
            RunSession.Host?.PlayerLeft(ToPlayer(id));
        }

        // ---------- 손님 → 방장 ----------

        [Rpc(SendTo.Server)]
        void HelloRpc(FixedString128Bytes authId, RpcParams p = default)
        {
            RunSession.Host?.PlayerJoined(ToPlayer(p.Receive.SenderClientId), authId.ToString());
            Broadcast(); // 새로 온 사람도 받게
        }

        public void Send(RunCommand c) =>
            CommandRpc((int)c.Type, c.A, c.B, c.C, c.List != null ? c.List.ToArray() : Array.Empty<int>());

        [Rpc(SendTo.Server)]
        void CommandRpc(int type, int a, int b, int c, int[] list, RpcParams p = default)
        {
            var host = RunSession.Host;
            if (host == null) return;
            if (!Enum.IsDefined(typeof(RunCommandType), type) || list == null || list.Length > 20) return;
            var cmd = new RunCommand { Type = (RunCommandType)type, A = a, B = b, C = c, List = new System.Collections.Generic.List<int>(list) };
            ulong sender = p.Receive.SenderClientId;
            var error = host.Apply(ToPlayer(sender), cmd);
            if (error != null)
                RefusedRpc(new FixedString128Bytes(error.Length > 40 ? error.Substring(0, 40) : error), RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void RefusedRpc(FixedString128Bytes reason, RpcParams p) => RunSession.ShowRefusal(reason.ToString());

        // ---------- 방장 → 손님 ----------

        // 판 모습은 조각(4KB)으로 나눠 보냄: Netcode 기본 최대 크기(6KB)를 넘지 않게
        const int ChunkSize = 4000;
        const int MaxChunks = 256;
        int sendSeq;
        int recvSeq = -1, recvCount;
        byte[][] recvParts;

        public void Broadcast()
        {
            if (!IsServer || RunSession.Host == null || !IsSpawned) return;
            var data = Pack(RunSession.Host.View());
            int count = (data.Length + ChunkSize - 1) / ChunkSize;
            if (count > MaxChunks) { Debug.LogError("[무당 멀티] 판 모습이 너무 큼"); return; }
            sendSeq++;
            for (int i = 0; i < count; i++)
            {
                int len = Math.Min(ChunkSize, data.Length - i * ChunkSize);
                var part = new byte[len];
                Buffer.BlockCopy(data, i * ChunkSize, part, 0, len);
                ViewChunkRpc(sendSeq, i, count, part);
            }
        }

        [Rpc(SendTo.NotServer)]
        void ViewChunkRpc(int seq, int index, int count, byte[] part)
        {
            if (count <= 0 || count > MaxChunks || index < 0 || index >= count || part == null || part.Length > ChunkSize) return;
            if (seq != recvSeq) { recvSeq = seq; recvCount = 0; recvParts = new byte[count][]; }
            if (recvParts.Length != count || recvParts[index] != null) return;
            recvParts[index] = part;
            if (++recvCount < count) return;
            var data = new byte[recvParts.Sum(p => p.Length)];
            int at = 0;
            foreach (var p in recvParts) { Buffer.BlockCopy(p, 0, data, at, p.Length); at += p.Length; }
            recvParts = null;
            var view = Unpack(data);
            if (view != null) RunSession.ApplyView(view);
        }

        static byte[] Pack(RunView view)
        {
            var json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(view));
            using var output = new MemoryStream();
            using (var gz = new GZipStream(output, CompressionMode.Compress)) gz.Write(json, 0, json.Length);
            return output.ToArray();
        }

        static RunView Unpack(byte[] data)
        {
            try
            {
                using var input = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
                using var output = new MemoryStream();
                var buffer = new byte[8192];
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    if (output.Length > MaxViewBytes) throw new InvalidDataException(Texts.T("runnet.01"));
                }
                return JsonUtility.FromJson<RunView>(Encoding.UTF8.GetString(output.ToArray()));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[무당 멀티] 판 모습을 못 읽음: " + e.Message);
                return null;
            }
        }
    }
}
