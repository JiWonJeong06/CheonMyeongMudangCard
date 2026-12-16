using System;
using System.Collections.Generic;
using Mudang.Core.Run;
using Mudang.Data;
using Mudang.Network;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.Run
{
    /// <summary>
    /// 씬이 바뀌어도 이어지는 지금 판. 화면은 여기서 판 · 전투를 읽고, 명령은 Do()로 보낸다.
    /// - 혼자 하기 · 방장: RunHost가 직접 계산 (방장은 바뀔 때마다 손님에게 판 모습을 보냄)
    /// - 손님: 방장이 보낸 판 모습으로 만든 「보기용 판」을 들고, 명령은 방장에게 보냄
    /// 씬(지도 · 전투)은 판 단계에 맞춰 바꾼다 (멀티면 방장이 바꾸고 손님은 따라감).
    /// </summary>
    public static class RunSession
    {
        public const string TitleScene = "Title";
        public const string MapScene = "Map";
        public const string BattleScene = "Battle";

        public static RunHost Host { get; private set; }
        public static RunState Current { get; private set; }
        public static BattleCore CurrentBattle { get; private set; }
        public static CoopSnap Coop { get; private set; } = new CoopSnap();
        public static bool IsMulti { get; private set; }
        public static bool IsClient => IsMulti && Host == null;
        public static int LocalPlayer { get; private set; }

        /// <summary>판 · 전투가 바뀜 → 화면 다시 그리기.</summary>
        public static event Action Changed;

        /// <summary>명령이 거절된 이유 등 (화면 아래 글).</summary>
        public static event Action<string> Message;

        /// <summary>타이틀에 돌아갔을 때 보여 줄 글 (방장이 나감 등).</summary>
        public static string TitleMessage;

        // ================= 시작 · 끝 =================

        /// <summary>새 판 (자리 1 · 2 · 3 순서의 캐릭터 = 진형). 저장한 판은 지움.</summary>
        public static void StartNew(IList<string> partyInSlotOrder)
        {
            RunSaveStore.Delete();
            var run = new RunState(GameData.Db, partyInSlotOrder, UnityEngine.Random.Range(1, int.MaxValue));
            run.SetShin(MetaStore.Shin); // 혼자 하기: 이 PC의 신내림. 멀티는 아직 정하지 않음 (물어볼 것)
            StartSolo(run);
        }

        /// <summary>저장한 판 이어 하기. 못 읽으면 이유.</summary>
        public static string Continue()
        {
            var run = RunSaveStore.Load(GameData.Db, out var error);
            if (run == null) return error ?? Texts.T("lobby.05");
            StartSolo(run);
            return null;
        }

        /// <summary>혼자 하기 (지도 · 전투 씬에서 바로 Play할 때는 loadScene = false).</summary>
        public static void StartSolo(RunState run, bool loadScene = true)
        {
            End();
            IsMulti = false;
            LocalPlayer = 0;
            SetHost(new RunHost(run, new[] { 0, 0, 0 }));
            if (loadScene) SyncScene();
            Changed?.Invoke();
        }

        /// <summary>멀티 방장: 대기실의 자리 주인(손님 번호)으로 판 시작. 손님들은 RunNet이 생기면 따라온다.</summary>
        public static void StartMultiHost(RunState run, IList<int> slotOwners)
        {
            End();
            IsMulti = true;
            LocalPlayer = RunHost.HostPlayer;
            SetHost(new RunHost(run, slotOwners));
            RunNet.SpawnForHost();
            SyncScene();
        }

        /// <summary>손님: 방장이 보낸 판 모습을 받음.</summary>
        public static void ApplyView(RunView view)
        {
            var run = RunState.FromView(GameData.Db, view, out var battle, out var error);
            if (run == null) { Debug.LogWarning("[무당 멀티] 판 모습을 못 읽음: " + error); return; }
            IsMulti = true;
            Host = null;
            LocalPlayer = NetworkManager.Singleton != null ? (int)NetworkManager.Singleton.LocalClientId : 0;
            Current = run;
            CurrentBattle = battle;
            Coop = view.Coop ?? new CoopSnap();
            Changed?.Invoke();
        }

        /// <summary>일시정지 [다시하기]를 보일지: 혼자 · 전투 중 · 저장한 판(이 전투를 고르기 직전)이 있음.</summary>
        public static bool CanRetryBattle =>
            !IsMulti && Host != null && Current != null && Current.Phase == RunPhase.Battle && Current.Current != null && RunSaveStore.Exists;

        /// <summary>이 전투를 처음부터 (2026-12-16 정지원): 저장한 판을 다시 읽고 같은 칸을 고름 → 같은 적 · 같은 손패. 못 하면 이유.</summary>
        public static string RetryBattle()
        {
            if (!CanRetryBattle) return Texts.T("lobby.05");
            int node = Current.Current.Id;
            var run = RunSaveStore.Load(GameData.Db, out var error);
            if (run == null) return error ?? Texts.T("lobby.05");
            var e = run.Choose(node);
            if (e != null) return e;
            StartSolo(run, false);
            Mudang.UI.SceneFade.Go(BattleScene, () => SceneManager.LoadScene(BattleScene));
            return null;
        }

        /// <summary>판을 내려놓음 (저장 파일은 그대로).</summary>
        public static void End()
        {
            if (Host != null) Host.Changed -= OnHostChanged;
            Host = null;
            Current = null;
            CurrentBattle = null;
            Coop = new CoopSnap();
            IsMulti = false;
        }

        /// <summary>타이틀로. 멀티면 방에서 나감 (방장이 나가면 판이 끝나고, 저장은 마지막으로 마친 칸까지).</summary>
        public static async void LeaveToTitle(string message = null)
        {
            bool multi = IsMulti;
            End();
            TitleMessage = message;
            if (multi && SessionManager.Instance != null) await SessionManager.Instance.LeaveAsync();
            Mudang.UI.SceneFade.Go(TitleScene, () => SceneManager.LoadScene(TitleScene));
        }

        /// <summary>멀티 연결이 끊김 (일부러 나간 게 아닐 때). 방장 PC의 저장은 마지막으로 마친 칸까지 남아 있음.</summary>
        public static void ConnectionLost(bool wasHost)
        {
            if (!IsMulti) return;
            LeaveToTitle(wasHost
                ? Texts.T("run.01")
                : Texts.T("run.02"));
        }

        static void SetHost(RunHost host)
        {
            Host = host;
            Host.Changed += OnHostChanged;
            Current = host.Run;
            CurrentBattle = host.Battle;
            Coop = host.Coop();
            // 판을 시작 · 이어 할 때도 저장 (첫 전투 전에 나가도 이어 하기 · 첫 전투도 다시하기)
            if (Current.CanSave) RunSaveStore.Save(Current);
        }

        static void OnHostChanged()
        {
            Current = Host.Run;
            CurrentBattle = Host.Battle;
            Coop = Host.Coop();
            // 저장: 칸을 고를 때(= 앞 칸을 마친 뒤)마다, 판이 끝나면 지움. 멀티면 방장 PC에만
            if (Current.CanSave) RunSaveStore.Save(Current);
            if (Current.Phase == RunPhase.Won || Current.Phase == RunPhase.Lost) RunSaveStore.Delete();
            if (IsMulti && RunNet.Instance != null) RunNet.Instance.Broadcast();
            SyncScene();
            Changed?.Invoke();
        }

        // ================= 명령 =================

        public static void Do(RunCommand command)
        {
            if (IsClient)
            {
                if (RunNet.Instance == null) { Message?.Invoke(Texts.T("run.03")); return; }
                RunNet.Instance.Send(command);
                return;
            }
            if (Host == null) return;
            Message?.Invoke(Host.Apply(LocalPlayer, command) ?? "");
        }

        /// <summary>방장이 손님 명령을 거절한 이유 (손님 PC).</summary>
        public static void ShowRefusal(string reason) => Message?.Invoke(reason);

        /// <summary>내가 이 자리 캐릭터를 조작하는지.</summary>
        public static bool ControlsSlot(int slot)
        {
            if (!IsMulti) return true;
            return slot >= 0 && slot < Coop.SlotOwner.Count && Coop.SlotOwner[slot] == LocalPlayer;
        }

        public static bool ControlsMember(int memberIndex) =>
            Current != null && memberIndex >= 0 && memberIndex < Current.Party.Count && ControlsSlot(Current.Party[memberIndex].Slot);

        public static string PlayerName(int p) => p == RunHost.HostPlayer ? Texts.T("lobby.22") : Texts.T("lobby.23", p);

        /// <summary>그 자리를 조작하는 사람 이름 (멀티일 때만).</summary>
        public static string SlotOwnerName(int slot) =>
            IsMulti && slot >= 0 && slot < Coop.SlotOwner.Count ? PlayerName(Coop.SlotOwner[slot]) : "";

        /// <summary>「 (1/2)」 같은 준비 · 투표 수 (멀티일 때만).</summary>
        public static string CountText(IList<int> list) => IsMulti ? $" ({list.Count}/{Coop.Players.Count})" : "";

        // ================= 씬 =================

        static string loading;

        static RunSession() => SceneManager.sceneLoaded += (s, m) => { if (s.name == loading) loading = null; };

        /// <summary>판 단계에 맞는 씬으로 (전투 · 보상 = 전투 씬, 나머지 = 지도 씬).</summary>
        static void SyncScene()
        {
            if (Current == null || IsClient) return;
            string want = Current.Phase == RunPhase.Battle || Current.Phase == RunPhase.Reward ? BattleScene : MapScene;
            if (SceneManager.GetActiveScene().name == want || loading == want) return;
            loading = want;
            // 어두워진 뒤 씬을 바꿈 (큰 전환은 로딩 화면, SceneFade)
            Mudang.UI.SceneFade.Go(want, () =>
            {
                var nm = NetworkManager.Singleton;
                if (IsMulti && nm != null && nm.IsServer && nm.SceneManager != null)
                    nm.SceneManager.LoadScene(want, LoadSceneMode.Single);
                else SceneManager.LoadScene(want);
            });
        }

        public static void GoToTitle() => Mudang.UI.SceneFade.Go(TitleScene, () => SceneManager.LoadScene(TitleScene));
    }
}
