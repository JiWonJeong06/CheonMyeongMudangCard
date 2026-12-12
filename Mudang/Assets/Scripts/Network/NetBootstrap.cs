using Unity.Netcode;
using UnityEngine;

namespace Mudang.Network
{
    /// <summary>
    /// 연결 도구 묶음(NetworkManager · SessionManager · 온라인 서비스)을 한 번만 만든다.
    /// 씬을 오가도 남아 있어야 해서 프리팹으로 만들고 DontDestroyOnLoad.
    /// 타이틀 씬에 다시 돌아와도 두 개가 되지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class NetBootstrap : MonoBehaviour
    {
        [SerializeField] GameObject netSystemsPrefab;

        void Awake()
        {
            if (NetworkManager.Singleton != null) return;
            var go = Instantiate(netSystemsPrefab);
            go.name = netSystemsPrefab.name;
            DontDestroyOnLoad(go);
        }
    }
}
