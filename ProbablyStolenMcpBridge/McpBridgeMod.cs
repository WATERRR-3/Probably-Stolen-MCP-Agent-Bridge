using UnityEngine;

namespace ProbablyStolenMcpBridge
{
    public class McpBridgeMod : IMod
    {
        public const string ModId = "ProbablyStolen.McpBridge";
        public const string ModVersion = "1.1.1";
        public const int DefaultPort = 19876;

        private GameObject _host;
        private McpBridgeBehaviour _behaviour;

        public void Init(ModManifest manifest)
        {
            Debug.Log("[McpBridge] Init v" + ModVersion + " (game " + PlayerStore.GAME_VERSION + ")");
        }

        public void OnEnable()
        {
            EnsureHost();
            _behaviour.StartServer(DefaultPort);
        }

        public void OnDisable()
        {
            if (_behaviour != null)
            {
                _behaviour.StopServer();
                _behaviour = null;
            }

            if (_host != null)
            {
                Object.Destroy(_host);
                _host = null;
            }
        }

        private void EnsureHost()
        {
            if (_host != null && _behaviour != null)
            {
                return;
            }

            _host = new GameObject("ProbablyStolenMcpBridgeHost");
            Object.DontDestroyOnLoad(_host);
            _behaviour = _host.AddComponent<McpBridgeBehaviour>();
        }
    }

    public class McpBridgeBehaviour : MonoBehaviour
    {
        private LocalHttpServer _server;
        private bool _hasSavedRunInBackground;
        private bool _previousRunInBackground;

        public void StartServer(int port)
        {
            StopServer();
            _previousRunInBackground = Application.runInBackground;
            _hasSavedRunInBackground = true;
            Application.runInBackground = true;
            _server = new LocalHttpServer(port);
            _server.Start();
        }

        public void StopServer()
        {
            if (_server != null)
            {
                _server.Stop();
                _server = null;
            }
            if (_hasSavedRunInBackground)
            {
                Application.runInBackground = _previousRunInBackground;
                _hasSavedRunInBackground = false;
            }
        }

        private void Update()
        {
            if (_server != null)
            {
                _server.Poll(8);
            }
        }

        private void OnDestroy()
        {
            StopServer();
        }
    }
}
