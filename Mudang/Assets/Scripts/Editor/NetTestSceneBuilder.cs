using Mudang.Network;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mudang.EditorTools
{
    /// <summary>
    /// 연결 시험 씬(Assets/Scenes/NetTest.unity)을 코드로 만든다.
    /// 메뉴: Mudang → 연결 시험 씬 다시 만들기. 명령줄: -executeMethod Mudang.EditorTools.NetTestSceneBuilder.Build
    /// </summary>
    public static class NetTestSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/NetTest.unity";

        [MenuItem("Mudang/연결 시험 씬 다시 만들기")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Main Camera", typeof(Camera));
            cam.tag = "MainCamera";
            var c = cam.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.12f, 0.12f, 0.15f);
            c.orthographic = true;

            var net = new GameObject("NetworkManager");
            var transport = net.AddComponent<UnityTransport>();
            var nm = net.AddComponent<NetworkManager>();
            nm.NetworkConfig = new NetworkConfig { NetworkTransport = transport, ConnectionApproval = true };

            var services = new GameObject("Services");
            services.AddComponent<GameServicesBootstrap>();
            services.AddComponent<SessionManager>();
            services.AddComponent<NetTestPanel>();

            EditorSceneManager.SaveScene(scene, ScenePath);

            // 빌드 목록 맨 앞에 넣기 (빌드 창 두 개로 시험할 때 바로 이 씬이 뜨게)
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != ScenePath) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();

            AssetDatabase.SaveAssets();
            Debug.Log("[무당] 연결 시험 씬을 만들었어요: " + ScenePath);
        }
    }
}
