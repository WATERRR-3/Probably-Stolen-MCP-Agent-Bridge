using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProbablyStolenMcpBridge
{
    public class LocalHttpServer
    {
        private const int MaxRequestBytes = 1024 * 1024;
        private const double ClientTimeoutSeconds = 3.0;

        private sealed class PendingClient
        {
            public TcpClient Client;
            public MemoryStream Buffer = new MemoryStream();
            public DateTime StartedAt = DateTime.UtcNow;
            public bool HeadersParsed;
            public int HeaderEndIndex = -1;
            public int ContentLength;
            public string Method;
            public string Path;
            public Dictionary<string, string> Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private readonly int _port;
        private TcpListener _listener;
        private readonly List<PendingClient> _clients = new List<PendingClient>();
        private readonly byte[] _readBuffer = new byte[8192];

        public LocalHttpServer(int port)
        {
            _port = port;
        }

        public void Start()
        {
            try
            {
                _listener = new TcpListener(IPAddress.Loopback, _port);
                _listener.Start(16);
                Debug.Log("[McpBridge] Listening on http://127.0.0.1:" + _port + "/");
            }
            catch (Exception ex)
            {
                Debug.LogError("[McpBridge] Failed to start listener on port " + _port + ": " + ex.Message);
                _listener = null;
            }
        }

        public void Stop()
        {
            for (int i = 0; i < _clients.Count; i++)
            {
                SafeClose(_clients[i]);
            }
            _clients.Clear();

            if (_listener != null)
            {
                try
                {
                    _listener.Stop();
                }
                catch
                {
                }
                _listener = null;
                Debug.Log("[McpBridge] Listener stopped.");
            }
        }

        public void Poll(int maxRequestsPerFrame)
        {
            if (_listener == null)
            {
                return;
            }

            try
            {
                while (_listener.Pending() && _clients.Count < 32)
                {
                    TcpClient tcp = _listener.AcceptTcpClient();
                    tcp.NoDelay = true;
                    _clients.Add(new PendingClient { Client = tcp });
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[McpBridge] Accept error: " + ex.Message);
            }

            int handled = 0;
            DateTime now = DateTime.UtcNow;

            for (int i = _clients.Count - 1; i >= 0; i--)
            {
                PendingClient pending = _clients[i];
                bool remove = false;

                try
                {
                    if ((now - pending.StartedAt).TotalSeconds > ClientTimeoutSeconds)
                    {
                        remove = true;
                    }
                    else
                    {
                        Socket sock = pending.Client.Client;
                        if (sock == null || !sock.Connected)
                        {
                            remove = true;
                        }
                        else
                        {
                            while (sock.Poll(0, SelectMode.SelectRead))
                            {
                                int available = sock.Available;
                                if (available <= 0)
                                {
                                    if (pending.Buffer.Length == 0)
                                    {
                                        remove = true;
                                    }
                                    break;
                                }

                                int toRead = Math.Min(available, _readBuffer.Length);
                                int read = sock.Receive(_readBuffer, 0, toRead, SocketFlags.None);
                                if (read <= 0)
                                {
                                    remove = true;
                                    break;
                                }

                                if (pending.Buffer.Length + read > MaxRequestBytes)
                                {
                                    SendJson(pending.Client, 413, ErrorObject("Request too large"));
                                    remove = true;
                                    break;
                                }

                                pending.Buffer.Write(_readBuffer, 0, read);
                            }

                            if (!remove && handled < maxRequestsPerFrame && TryProcessRequest(pending))
                            {
                                handled++;
                                remove = true;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[McpBridge] Client error: " + ex.Message);
                    remove = true;
                }

                if (remove)
                {
                    SafeClose(pending);
                    _clients.RemoveAt(i);
                }
            }
        }

        private bool TryProcessRequest(PendingClient pending)
        {
            byte[] data = pending.Buffer.ToArray();

            if (!pending.HeadersParsed)
            {
                int headerEnd = FindHeaderEnd(data);
                if (headerEnd < 0)
                {
                    return false;
                }

                string headerText = Encoding.ASCII.GetString(data, 0, headerEnd);
                string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0)
                {
                    SendJson(pending.Client, 400, ErrorObject("Empty HTTP request"));
                    return true;
                }

                string[] reqParts = lines[0].Split(' ');
                if (reqParts.Length < 2)
                {
                    SendJson(pending.Client, 400, ErrorObject("Malformed HTTP request line"));
                    return true;
                }

                pending.Method = reqParts[0].ToUpperInvariant();
                ParsePathAndQuery(reqParts[1], out string path, pending.Query);
                pending.Path = path;
                pending.ContentLength = 0;

                for (int i = 1; i < lines.Length; i++)
                {
                    string line = lines[i];
                    int colon = line.IndexOf(':');
                    if (colon <= 0)
                    {
                        continue;
                    }
                    string name = line.Substring(0, colon).Trim();
                    string value = line.Substring(colon + 1).Trim();
                    if (string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!int.TryParse(value, out int len) || len < 0 || len > MaxRequestBytes)
                        {
                            SendJson(pending.Client, 400, ErrorObject("Invalid Content-Length"));
                            return true;
                        }
                        pending.ContentLength = len;
                    }
                }

                pending.HeaderEndIndex = headerEnd + 4;
                pending.HeadersParsed = true;
            }

            int bodyReceived = data.Length - pending.HeaderEndIndex;
            if (bodyReceived < pending.ContentLength)
            {
                return false;
            }

            string body = string.Empty;
            if (pending.ContentLength > 0)
            {
                body = Encoding.UTF8.GetString(data, pending.HeaderEndIndex, pending.ContentLength);
            }

            Dispatch(pending.Client, pending.Method, pending.Path, pending.Query, body);
            return true;
        }

        private static void Dispatch(
            TcpClient client,
            string method,
            string path,
            Dictionary<string, string> query,
            string body)
        {
            try
            {
                if (method == "GET" && path == "/health")
                {
                    var health = new JObject
                    {
                        ["ok"] = true,
                        ["mod"] = McpBridgeMod.ModId,
                        ["version"] = McpBridgeMod.ModVersion,
                        ["gameVersion"] = PlayerStore.GAME_VERSION,
                        ["endpoints"] = new JArray(
                            "/health",
                            "/state",
                            "/containers/nested",
                            "/catalog",
                            "/logs",
                            "/descriptions",
                            "/action",
                            "/actions"),
                        ["autosaveBlockReason"] = GameStateReader.Safe(() => AutosaveHelper.GetBlockReason(), null)
                    };
                    SendJson(client, 200, health);
                    return;
                }

                if (method == "GET" && path == "/state")
                {
                    JObject snapshot = GameStateReader.BuildSnapshot(query);
                    SendJson(client, 200, snapshot);
                    return;
                }

                if (method == "GET" && path == "/containers/nested")
                {
                    JObject nested = NestedContainerHelper.BuildNestedSnapshot(query);
                    SendJson(client, 200, nested);
                    return;
                }

                if (method == "GET" && path == "/catalog")
                {
                    JObject catalog = WorldAndCatalogReader.BuildCatalog(query);
                    SendJson(client, 200, catalog);
                    return;
                }

                if (method == "GET" && path == "/logs")
                {
                    JObject logs = WorldAndCatalogReader.BuildLogs(query);
                    SendJson(client, 200, logs);
                    return;
                }

                if (method == "GET" && path == "/descriptions")
                {
                    JObject descs = WorldAndCatalogReader.BuildDescriptions(query);
                    SendJson(client, 200, descs);
                    return;
                }

                if (method == "POST" && path == "/action")
                {
                    if (string.IsNullOrWhiteSpace(body))
                    {
                        SendJson(client, 400, ErrorObject("Request body is required"));
                        return;
                    }

                    JObject req;
                    try
                    {
                        req = JObject.Parse(body);
                    }
                    catch (JsonException ex)
                    {
                        SendJson(client, 400, ErrorObject("Invalid JSON body: " + ex.Message));
                        return;
                    }

                    JObject result = GameActionExecutor.Execute(req);
                    SendJson(client, 200, result);
                    return;
                }

                if (method == "POST" && path == "/actions")
                {
                    if (string.IsNullOrWhiteSpace(body))
                    {
                        SendJson(client, 400, ErrorObject("Request body is required"));
                        return;
                    }

                    JObject req;
                    try
                    {
                        req = JObject.Parse(body);
                    }
                    catch (JsonException ex)
                    {
                        SendJson(client, 400, ErrorObject("Invalid JSON body: " + ex.Message));
                        return;
                    }

                    JArray actions = req["actions"] as JArray;
                    if (actions == null)
                    {
                        SendJson(client, 400, ErrorObject("Missing 'actions' array"));
                        return;
                    }

                    bool stopOnError = GetBoolProp(req, "stopOnError", true);
                    bool includeState = GetBoolProp(req, "includeState", false);
                    bool compactState = GetBoolProp(req, "compact", true);
                    bool drainDialogue = GetBoolProp(req, "drainDialogue", false);
                    string sections = GetStringProp(req, "sections", null);

                    var results = new JArray();
                    bool allOk = true;
                    bool stoppedOnError = false;
                    int executed = 0;

                    for (int i = 0; i < actions.Count; i++)
                    {
                        JObject item = actions[i] as JObject;
                        JObject stepResult;
                        if (item == null)
                        {
                            stepResult = new JObject
                            {
                                ["ok"] = false,
                                ["error"] = "Action entry at index " + i + " must be a JSON object"
                            };
                        }
                        else
                        {
                            stepResult = GameActionExecutor.Execute(item);
                        }

                        results.Add(stepResult);
                        executed++;

                        bool stepOk = GetBoolProp(stepResult, "ok", false);
                        if (!stepOk)
                        {
                            allOk = false;
                            if (stopOnError)
                            {
                                stoppedOnError = true;
                                break;
                            }
                        }
                    }

                    int drainedLines = 0;
                    JArray drainedTexts = null;
                    if (drainDialogue)
                    {
                        GameActionExecutor.DrainNonChoiceDialogueWithTexts(
                            25,
                            out drainedLines,
                            out drainedTexts,
                            out bool _,
                            out JArray _);
                    }

                    var batchResponse = new JObject
                    {
                        ["ok"] = allOk,
                        ["executed"] = executed,
                        ["total"] = actions.Count,
                        ["stoppedOnError"] = stoppedOnError,
                        ["results"] = results
                    };

                    if (drainDialogue)
                    {
                        batchResponse["drainedDialogueLines"] = drainedLines;
                        batchResponse["drainedTexts"] = drainedTexts ?? new JArray();
                    }

                    if (includeState)
                    {
                        var stateQuery = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        if (compactState)
                        {
                            stateQuery["compact"] = "1";
                        }
                        if (!string.IsNullOrWhiteSpace(sections))
                        {
                            stateQuery["sections"] = sections;
                        }
                        batchResponse["state"] = GameStateReader.BuildSnapshot(stateQuery);
                    }

                    SendJson(client, 200, batchResponse);
                    return;
                }

                SendJson(client, 404, ErrorObject("Not found: " + method + " " + path));
            }
            catch (Exception ex)
            {
                Debug.LogError("[McpBridge] Request failed (" + method + " " + path + "): " + ex);
                SendJson(client, 500, ErrorObject(ex.Message));
            }
        }

        private static int FindHeaderEnd(byte[] data)
        {
            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                {
                    return i;
                }
            }
            return -1;
        }

        private static void ParsePathAndQuery(string rawTarget, out string path, Dictionary<string, string> query)
        {
            int qIdx = rawTarget.IndexOf('?');
            if (qIdx < 0)
            {
                path = rawTarget;
                return;
            }

            path = rawTarget.Substring(0, qIdx);
            string queryString = rawTarget.Substring(qIdx + 1);
            if (string.IsNullOrEmpty(queryString))
            {
                return;
            }

            string[] pairs = queryString.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                if (string.IsNullOrEmpty(pair))
                {
                    continue;
                }
                int eq = pair.IndexOf('=');
                if (eq < 0)
                {
                    query[Uri.UnescapeDataString(pair.Replace('+', ' '))] = string.Empty;
                }
                else
                {
                    string key = Uri.UnescapeDataString(pair.Substring(0, eq).Replace('+', ' '));
                    string val = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                    query[key] = val;
                }
            }
        }

        private static bool GetBoolProp(JObject obj, string key, bool defaultValue)
        {
            if (obj == null) return defaultValue;
            JToken tok = obj[key];
            if (tok == null || tok.Type == JTokenType.Null) return defaultValue;
            return tok.Value<bool>();
        }

        private static string GetStringProp(JObject obj, string key, string defaultValue)
        {
            if (obj == null) return defaultValue;
            JToken tok = obj[key];
            if (tok == null || tok.Type == JTokenType.Null) return defaultValue;
            string s = tok.Value<string>();
            return s != null ? s : defaultValue;
        }

        private static JObject ErrorObject(string message)
        {
            return new JObject
            {
                ["ok"] = false,
                ["error"] = message ?? "Unknown error"
            };
        }

        private static void SendJson(TcpClient client, int statusCode, JObject payload)
        {
            string reason = GetReasonPhrase(statusCode);
            string json = payload.ToString(Formatting.None);
            byte[] bodyBytes = Encoding.UTF8.GetBytes(json);
            string header =
                "HTTP/1.1 " + statusCode + " " + reason + "\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Content-Length: " + bodyBytes.Length + "\r\n" +
                "Connection: close\r\n" +
                "\r\n";
            byte[] headerBytes = Encoding.ASCII.GetBytes(header);

            NetworkStream stream = client.GetStream();
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(bodyBytes, 0, bodyBytes.Length);
            stream.Flush();
        }

        private static string GetReasonPhrase(int statusCode)
        {
            switch (statusCode)
            {
                case 200: return "OK";
                case 400: return "Bad Request";
                case 404: return "Not Found";
                case 413: return "Payload Too Large";
                case 500: return "Internal Server Error";
                default: return "OK";
            }
        }

        private static void SafeClose(PendingClient pending)
        {
            if (pending == null)
            {
                return;
            }
            try
            {
                pending.Buffer?.Dispose();
            }
            catch
            {
            }
            try
            {
                pending.Client?.Close();
            }
            catch
            {
            }
        }
    }
}
