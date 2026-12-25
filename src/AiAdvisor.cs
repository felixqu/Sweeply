using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Sweeply
{
    public class AiPresetInfo
    {
        public string Name { get; set; }
        public string BaseUrl { get; set; }
        public string DefaultModel { get; set; }
        public string[] SuggestedModels { get; set; }
        public string Hint { get; set; }
        public bool KeyOptional { get; set; }
    }

    public class ModelListResult
    {
        public bool Success { get; set; }
        public List<string> Models { get; set; }
        public string ErrorMessage { get; set; }
        public long ElapsedMs { get; set; }

        public ModelListResult()
        {
            Models = new List<string>();
        }
    }

    public class AiAdviceResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string Verdict { get; set; }       // e.g. "可安全卸载" / "建议保留" / "建议关闭自启" / "按需保留"
        public string VerdictTone { get; set; }   // "green" | "blue" | "amber" | "red"
        public string RiskLevel { get; set; }     // "低风险" | "中风险" | "高风险"
        public string Summary { get; set; }       // What this software / startup item actually does
        public string Reason { get; set; }        // Concrete impact of uninstalling or disabling
        public string ModelUsed { get; set; }
        public long ElapsedMs { get; set; }
    }

    public static class AiAdvisor
    {
        private static readonly ConcurrentDictionary<string, AiAdviceResult> ResultCache =
            new ConcurrentDictionary<string, AiAdviceResult>(StringComparer.OrdinalIgnoreCase);

        public static readonly AiPresetInfo[] Presets = new AiPresetInfo[]
        {
            new AiPresetInfo { Name = "DeepSeek", BaseUrl = "https://api.deepseek.com/v1", DefaultModel = "deepseek-chat", SuggestedModels = new string[] { "deepseek-chat", "deepseek-reasoner" }, Hint = "性价比高，中文分析精准（需 DeepSeek API Key）", KeyOptional = false },
            new AiPresetInfo { Name = "OpenAI", BaseUrl = "https://api.openai.com/v1", DefaultModel = "gpt-4o-mini", SuggestedModels = new string[] { "gpt-4o-mini", "gpt-4.1-mini", "gpt-4o" }, Hint = "OpenAI 官方接口（如用国内代理请填代理 Base URL）", KeyOptional = false },
            new AiPresetInfo { Name = "通义千问 (DashScope)", BaseUrl = "https://dashscope.aliyuncs.com/compatible-mode/v1", DefaultModel = "qwen-plus", SuggestedModels = new string[] { "qwen-plus", "qwen-turbo", "qwen-max" }, Hint = "阿里云百炼 OpenAI 兼容接口，国内直连快", KeyOptional = false },
            new AiPresetInfo { Name = "智谱 BigModel (GLM)", BaseUrl = "https://open.bigmodel.cn/api/paas/v4", DefaultModel = "glm-4-flash", SuggestedModels = new string[] { "glm-4-flash", "glm-4-air", "glm-4-plus" }, Hint = "智谱开放平台（glm-4-flash 免费/极速）", KeyOptional = false },
            new AiPresetInfo { Name = "硅基流动 (SiliconFlow)", BaseUrl = "https://api.siliconflow.cn/v1", DefaultModel = "Qwen/Qwen2.5-7B-Instruct", SuggestedModels = new string[] { "Qwen/Qwen2.5-7B-Instruct", "deepseek-ai/DeepSeek-V3" }, Hint = "聚合多款开源模型，国内直连稳定", KeyOptional = false },
            new AiPresetInfo { Name = "Google Gemini", BaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai", DefaultModel = "gemini-2.5-flash", SuggestedModels = new string[] { "gemini-2.5-flash", "gemini-2.5-pro", "gemini-2.0-flash" }, Hint = "Google AI Studio OpenAI 兼容端点", KeyOptional = false },
            new AiPresetInfo { Name = "Ollama (本地模型)", BaseUrl = "http://localhost:11434/v1", DefaultModel = "qwen2.5:7b", SuggestedModels = new string[] { "qwen2.5:7b", "llama3.2:latest", "deepseek-r1:8b" }, Hint = "完全本地运行、零隐私上传，API Key 可留空", KeyOptional = true },
            new AiPresetInfo { Name = "自定义 (OpenAI 兼容)", BaseUrl = "https://api.openai.com/v1", DefaultModel = "gpt-4o-mini", SuggestedModels = new string[] { "gpt-4o-mini" }, Hint = "兼容 OpenRouter / OneAPI / NewAPI / LM Studio 等", KeyOptional = true }
        };

        static AiAdvisor()
        {
            try
            {
                // Enable TLS 1.2 (and TLS 1.3 where supported) on .NET Framework 4.x
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
            }
            catch
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            }
        }

        public static bool TryGetCached(string cacheKey, out AiAdviceResult result)
        {
            return ResultCache.TryGetValue(cacheKey, out result);
        }

        public static void ClearCache()
        {
            ResultCache.Clear();
        }

        public static void RemoveCached(string cacheKey)
        {
            AiAdviceResult ignored;
            ResultCache.TryRemove(cacheKey, out ignored);
        }

        public static bool ValidateEndpointForRequest(string endpoint, string apiKey, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                errorMessage = "API Base URL 格式无效，请填写完整的 https:// 或 http:// 地址。";
                return false;
            }

            Uri uri;
            if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out uri))
            {
                errorMessage = "API Base URL 格式无效，请填写完整的 https:// 或 http:// 地址。";
                return false;
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "API Base URL 仅支持 https:// 或 http:// 协议。";
                return false;
            }

            if (!string.IsNullOrEmpty(apiKey))
            {
                for (int i = 0; i < apiKey.Length; i++)
                {
                    if (char.IsControl(apiKey[i]))
                    {
                        errorMessage = "API Key 包含非法控制字符或换行符，请重新粘贴。";
                        return false;
                    }
                }
            }

            if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !AppSettingsData.IsLocalOrPrivateEndpoint(endpoint) &&
                !string.IsNullOrWhiteSpace(apiKey))
            {
                errorMessage = "安全拦截：禁止通过未加密的 http:// 向公网地址发送 API Key，请改用 https://（本机及局域网地址如 192.168.x.x / 10.x.x.x / 172.16-31.x.x / 100.64-127.x.x 除外）。";
                return false;
            }

            return true;
        }

        public static ModelListResult FetchModels(string baseUrl, string apiKey)
        {
            ModelListResult res = new ModelListResult();
            string endpoint = NormalizeModelsEndpoint(baseUrl);
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                res.ErrorMessage = "请先填写有效的 API Base URL。";
                return res;
            }

            string validationErr;
            if (!ValidateEndpointForRequest(endpoint, apiKey, out validationErr))
            {
                res.ErrorMessage = validationErr;
                return res;
            }

            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(endpoint);
                req.Method = "GET";
                req.Accept = "application/json";
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;
                req.AllowAutoRedirect = false;
                req.UserAgent = "Sweeply/1.5";
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    req.Headers["Authorization"] = "Bearer " + apiKey.Trim();
                }

                string body;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    body = sr.ReadToEnd();
                }

                sw.Stop();
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 16 * 1024 * 1024;
                object parsed = js.DeserializeObject(body);

                HashSet<string> unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                ExtractModelIds(parsed, unique);

                List<string> list = new List<string>(unique);
                list.Sort(StringComparer.OrdinalIgnoreCase);

                if (list.Count == 0)
                {
                    res.ErrorMessage = "接口返回成功，但未解析到任何模型 ID。";
                    return res;
                }

                res.Success = true;
                res.Models = list;
                res.ElapsedMs = sw.ElapsedMilliseconds;
                return res;
            }
            catch (WebException wex)
            {
                sw.Stop();
                string detail = wex.Message;
                try
                {
                    HttpWebResponse errResp = wex.Response as HttpWebResponse;
                    if (errResp != null)
                    {
                        int code = (int)errResp.StatusCode;
                        string errBody = string.Empty;
                        using (StreamReader sr = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                        {
                            errBody = sr.ReadToEnd();
                        }
                        if (errBody.Length > 200) errBody = errBody.Substring(0, 200) + "...";
                        detail = string.Format("HTTP {0}：{1}", code, string.IsNullOrWhiteSpace(errBody) ? errResp.StatusDescription : errBody);
                    }
                }
                catch { }
                res.ErrorMessage = "拉取模型列表失败 — " + detail;
                return res;
            }
            catch (Exception ex)
            {
                sw.Stop();
                res.ErrorMessage = "拉取模型列表异常 — " + ex.Message;
                return res;
            }
        }

        private static string NormalizeModelsEndpoint(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) return string.Empty;
            string u = baseUrl.Trim().TrimEnd('/');
            if (u.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                u = u.Substring(0, u.Length - "/chat/completions".Length).TrimEnd('/');
            }
            if (u.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
            {
                return u;
            }
            return u + "/models";
        }

        private static void ExtractModelIds(object parsed, HashSet<string> sink)
        {
            if (parsed == null) return;

            // OpenAI / DeepSeek / DashScope / Gemini / SiliconFlow: { "data": [ { "id": "..." } ] }
            // Ollama / Google native: { "models": [ { "name": "..." } ] }
            Dictionary<string, object> dict = parsed as Dictionary<string, object>;
            if (dict != null)
            {
                object arrObj;
                if (dict.TryGetValue("data", out arrObj))
                {
                    ExtractModelsFromArray(arrObj as object[], sink);
                }
                if (dict.TryGetValue("models", out arrObj))
                {
                    ExtractModelsFromArray(arrObj as object[], sink);
                }
                return;
            }

            object[] rawArr = parsed as object[];
            if (rawArr != null)
            {
                ExtractModelsFromArray(rawArr, sink);
            }
        }

        private static void ExtractModelsFromArray(object[] arr, HashSet<string> sink)
        {
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                string id = null;
                if (arr[i] is string)
                {
                    id = (string)arr[i];
                }
                else
                {
                    Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                    if (item != null)
                    {
                        id = GetStr(item, "id");
                        if (string.IsNullOrWhiteSpace(id)) id = GetStr(item, "name");
                        if (string.IsNullOrWhiteSpace(id)) id = GetStr(item, "model");
                    }
                }
                if (!string.IsNullOrWhiteSpace(id))
                {
                    string clean = id.Trim();
                    // Gemini OpenAI endpoint sometimes prefixes "models/"
                    if (clean.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                    {
                        clean = clean.Substring(7);
                    }
                    if (!string.IsNullOrWhiteSpace(clean)) sink.Add(clean);
                }
            }
        }

        public static AiAdviceResult TestConnection(string baseUrl, string apiKey, string model)
        {
            string sys = "你是一个连接测试助手，只回复 OK 两个字母即可。";
            string user = "Reply OK";
            return CallChatCompletion(baseUrl, apiKey, model, sys, user, 16, 15000);
        }

        public static AiAdviceResult AnalyzeApp(InstalledApp app, bool bypassCache)
        {
            if (app == null) return Fail("未选择应用。");
            string cacheKey = "APP|" + app.Id;
            if (!bypassCache)
            {
                AiAdviceResult cached;
                if (ResultCache.TryGetValue(cacheKey, out cached)) return cached;
            }

            AppSettingsData cfg = AppSettings.Current;
            if (!cfg.IsAiConfigured()) return Fail("请先点击顶栏「AI 配置」设置大模型 API。");

            string sysPrompt =
                "你是 Windows 11 系统优化与软件安全顾问。用户正在用卸载清理工具查看电脑里已安装的一个软件，请你简明、准确地用中文分析该软件是什么、是否建议卸载。\n" +
                "必须严格只输出一个合法 JSON 对象（不要 markdown 代码块，不要多余解释），字段如下：\n" +
                "{\n" +
                "  \"verdict\": \"从以下五选一：建议保留 / 按需卸载 / 可安全卸载 / 建议清理残留 / 谨慎操作\",\n" +
                "  \"risk\": \"从以下三选一：低风险 / 中风险 / 高风险\",\n" +
                "  \"summary\": \"1-2句话通俗说明该软件或组件的实际用途与来源\",\n" +
                "  \"reason\": \"1-2句话说明卸载后会有什么具体影响，以及给普通用户的明确建议\"\n" +
                "}";

            StringBuilder userPrompt = new StringBuilder();
            userPrompt.AppendLine("请分析以下 Windows 已安装应用：");
            userPrompt.AppendLine("- 名称: " + (app.DisplayName ?? ""));
            userPrompt.AppendLine("- 发布者: " + (app.Publisher ?? ""));
            userPrompt.AppendLine("- 版本: " + (app.Version ?? ""));
            userPrompt.AppendLine("- 类型: " + (app.CategoryBadge ?? ""));
            if (app.IsBroken) userPrompt.AppendLine("- 状态: 失效残留 (" + (app.BrokenReason ?? "") + ")");
            if (app.IsHiddenComponent) userPrompt.AppendLine("- 备注: Windows 设置中隐藏的后台伴生组件");
            if (!string.IsNullOrWhiteSpace(app.SizeText) && app.SizeText != "—") userPrompt.AppendLine("- 体积: " + app.SizeText);
            if (!string.IsNullOrWhiteSpace(app.PrimaryLocation)) userPrompt.AppendLine("- 安装路径: " + SanitizeUserPath(app.PrimaryLocation));
            if (!string.IsNullOrWhiteSpace(app.PackageName)) userPrompt.AppendLine("- Appx 包名: " + app.PackageName);

            AiAdviceResult res = CallChatCompletion(cfg.AiBaseUrl, cfg.AiApiKey, cfg.AiModel, sysPrompt, userPrompt.ToString(), 320, 30000);
            if (res.Success)
            {
                ResultCache[cacheKey] = res;
            }
            return res;
        }

        public static AiAdviceResult AnalyzeStartup(StartupItem item, bool bypassCache)
        {
            if (item == null) return Fail("未选择自启项。");
            string cacheKey = "STARTUP|" + item.Id;
            if (!bypassCache)
            {
                AiAdviceResult cached;
                if (ResultCache.TryGetValue(cacheKey, out cached)) return cached;
            }

            AppSettingsData cfg = AppSettings.Current;
            if (!cfg.IsAiConfigured()) return Fail("请先点击顶栏「AI 配置」设置大模型 API。");

            string sysPrompt =
                "你是 Windows 11 系统优化与开机启动项顾问。用户正在查看电脑中的一个开机自启项或计划任务，请你简明、准确地用中文说明它是干什么的，以及是否建议关闭自启或删除。\n" +
                "必须严格只输出一个合法 JSON 对象（不要 markdown 代码块，不要多余解释），字段如下：\n" +
                "{\n" +
                "  \"verdict\": \"从以下五选一：建议保留 / 按需关闭 / 建议关闭自启 / 建议直接删除 / 谨慎操作\",\n" +
                "  \"risk\": \"从以下三选一：低风险 / 中风险 / 高风险\",\n" +
                "  \"summary\": \"1-2句话通俗说明该自启项或计划任务的实际作用\",\n" +
                "  \"reason\": \"1-2句话说明禁用或删除后的实际影响（例如是否影响硬件功能、或用时再手动开即可）\"\n" +
                "}";

            StringBuilder userPrompt = new StringBuilder();
            userPrompt.AppendLine("请分析以下 Windows 开机自启 / 计划任务项：");
            userPrompt.AppendLine("- 显示名称: " + (item.DisplayName ?? ""));
            userPrompt.AppendLine("- 键名/任务名: " + (item.Name ?? ""));
            userPrompt.AppendLine("- 发布者: " + (item.Publisher ?? "未知"));
            userPrompt.AppendLine("- 来源: " + (item.SourceLabel ?? ""));
            if (!string.IsNullOrWhiteSpace(item.TriggerSummary)) userPrompt.AppendLine("- 触发方式: " + item.TriggerSummary);
            userPrompt.AppendLine("- 当前状态: " + item.StatusLabel);
            if (item.IsTargetMissing) userPrompt.AppendLine("- 异常: 目标可执行文件已丢失");
            if (item.IsDuplicate) userPrompt.AppendLine("- 异常: 检测到重复自启 (" + (item.DuplicateHint ?? "") + ")");
            if (!string.IsNullOrWhiteSpace(item.ExecutableFileName)) userPrompt.AppendLine("- 可执行文件: " + item.ExecutableFileName);
            if (!string.IsNullOrWhiteSpace(item.Command)) userPrompt.AppendLine("- 启动命令: " + SanitizeUserPath(item.Command));

            AiAdviceResult res = CallChatCompletion(cfg.AiBaseUrl, cfg.AiApiKey, cfg.AiModel, sysPrompt, userPrompt.ToString(), 320, 30000);
            if (res.Success)
            {
                ResultCache[cacheKey] = res;
            }
            return res;
        }

        private static string SanitizeUserPath(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                return Regex.Replace(raw, Regex.Escape(userProfile), "%USERPROFILE%", RegexOptions.IgnoreCase);
            }
            return raw;
        }

        private static AiAdviceResult CallChatCompletion(
            string baseUrl,
            string apiKey,
            string model,
            string systemPrompt,
            string userPrompt,
            int maxTokens,
            int timeoutMs)
        {
            string endpoint = NormalizeEndpoint(baseUrl);
            if (string.IsNullOrWhiteSpace(endpoint)) return Fail("API Base URL 无效。");
            if (string.IsNullOrWhiteSpace(model)) return Fail("模型名称不能为空。");

            string validationErr;
            if (!ValidateEndpointForRequest(endpoint, apiKey, out validationErr))
            {
                return Fail(validationErr);
            }

            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = model.Trim();
                payload["temperature"] = 0.2;
                payload["max_tokens"] = maxTokens;
                payload["messages"] = new object[]
                {
                    new Dictionary<string, object> { { "role", "system" }, { "content", systemPrompt } },
                    new Dictionary<string, object> { { "role", "user" }, { "content", userPrompt } }
                };

                string jsonBody = js.Serialize(payload);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(endpoint);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Accept = "application/json";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = false;
                req.UserAgent = "Sweeply/1.5";
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    req.Headers["Authorization"] = "Bearer " + apiKey.Trim();
                }

                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                }

                string responseText;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    responseText = sr.ReadToEnd();
                }

                sw.Stop();
                string content = ExtractAssistantContent(js, responseText);
                if (string.IsNullOrWhiteSpace(content))
                {
                    return Fail("模型返回内容为空。");
                }

                AiAdviceResult parsed = ParseStructuredAdvice(js, content);
                parsed.Success = true;
                parsed.ModelUsed = model.Trim();
                parsed.ElapsedMs = sw.ElapsedMilliseconds;
                return parsed;
            }
            catch (WebException wex)
            {
                sw.Stop();
                string detail = wex.Message;
                try
                {
                    HttpWebResponse errResp = wex.Response as HttpWebResponse;
                    if (errResp != null)
                    {
                        int code = (int)errResp.StatusCode;
                        string errBody = string.Empty;
                        using (StreamReader sr = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                        {
                            errBody = sr.ReadToEnd();
                        }
                        if (errBody.Length > 260) errBody = errBody.Substring(0, 260) + "...";
                        detail = string.Format("HTTP {0}：{1}", code, string.IsNullOrWhiteSpace(errBody) ? errResp.StatusDescription : errBody);
                    }
                }
                catch { }
                return Fail("请求大模型失败 — " + detail);
            }
            catch (Exception ex)
            {
                sw.Stop();
                return Fail("请求异常 — " + ex.Message);
            }
        }

        private static string NormalizeEndpoint(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl)) return string.Empty;
            string u = baseUrl.Trim().TrimEnd('/');
            if (u.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                return u;
            }
            return u + "/chat/completions";
        }

        private static string ExtractAssistantContent(JavaScriptSerializer js, string responseJson)
        {
            Dictionary<string, object> root = js.DeserializeObject(responseJson) as Dictionary<string, object>;
            if (root == null) return string.Empty;

            object choicesObj;
            if (!root.TryGetValue("choices", out choicesObj)) return string.Empty;
            object[] choices = choicesObj as object[];
            if (choices == null || choices.Length == 0) return string.Empty;

            Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
            if (first == null) return string.Empty;

            object msgObj;
            if (first.TryGetValue("message", out msgObj))
            {
                Dictionary<string, object> msg = msgObj as Dictionary<string, object>;
                if (msg != null)
                {
                    object contentObj;
                    if (msg.TryGetValue("content", out contentObj) && contentObj != null)
                    {
                        return contentObj.ToString().Trim();
                    }
                }
            }
            return string.Empty;
        }

        private static AiAdviceResult ParseStructuredAdvice(JavaScriptSerializer js, string content)
        {
            string cleaned = content.Trim();
            // Strip optional markdown ```json ... ``` fences
            Match fence = Regex.Match(cleaned, @"```(?:json)?\s*(\{[\s\S]*?\})\s*```", RegexOptions.IgnoreCase);
            if (fence.Success)
            {
                cleaned = fence.Groups[1].Value.Trim();
            }
            else
            {
                int firstBrace = cleaned.IndexOf('{');
                int lastBrace = cleaned.LastIndexOf('}');
                if (firstBrace >= 0 && lastBrace > firstBrace)
                {
                    cleaned = cleaned.Substring(firstBrace, lastBrace - firstBrace + 1);
                }
            }

            try
            {
                Dictionary<string, object> obj = js.DeserializeObject(cleaned) as Dictionary<string, object>;
                if (obj != null && (obj.ContainsKey("summary") || obj.ContainsKey("verdict")))
                {
                    string verdict = GetStr(obj, "verdict");
                    string risk = GetStr(obj, "risk");
                    string summary = GetStr(obj, "summary");
                    string reason = GetStr(obj, "reason");

                    if (string.IsNullOrWhiteSpace(verdict)) verdict = "AI 建议";
                    if (string.IsNullOrWhiteSpace(risk)) risk = "低风险";

                    return new AiAdviceResult
                    {
                        Verdict = verdict,
                        VerdictTone = MapVerdictTone(verdict, risk),
                        RiskLevel = risk,
                        Summary = string.IsNullOrWhiteSpace(summary) ? content : summary,
                        Reason = reason ?? string.Empty
                    };
                }
            }
            catch { }

            // Graceful fallback for non-JSON responses (e.g. test ping or small local models)
            return new AiAdviceResult
            {
                Verdict = "AI 分析结果",
                VerdictTone = "blue",
                RiskLevel = "供参考",
                Summary = content.Trim(),
                Reason = string.Empty
            };
        }

        private static string MapVerdictTone(string verdict, string risk)
        {
            string v = verdict ?? string.Empty;
            string r = risk ?? string.Empty;
            if (v.Contains("谨慎") || r.Contains("高")) return "red";
            if (v.Contains("关闭") || v.Contains("清理") || v.Contains("删除") || v.Contains("可安全卸载")) return "amber";
            if (v.Contains("保留")) return "green";
            return "blue";
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            object v;
            if (dict.TryGetValue(key, out v) && v != null) return v.ToString().Trim();
            return string.Empty;
        }

        private static AiAdviceResult Fail(string message)
        {
            return new AiAdviceResult
            {
                Success = false,
                ErrorMessage = message
            };
        }
    }
}
