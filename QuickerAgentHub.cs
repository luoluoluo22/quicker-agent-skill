using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Quicker.Public;
using System.Windows;
using System.Threading.Tasks;

// Quicker Agent Hub: 负责接收并执行 Agent 通过 JSON 文件投递过来的命令
public static string Exec(IStepContext context)
{
    string inputParam = (context.GetVarValue("quicker_in_param") as string ?? "").Trim();
    
    // DEBUG LOG
    try { File.WriteAllText(@"F:\Desktop\kaifa\quicker-skill\agent-hub-debug.log", $"[{DateTime.Now}] Received: {inputParam}"); } catch {}

    // Fallback: 如果没有通过参数输入，尝试从特定的环境变量或剪贴板获取（适用于调试）
    if (string.IsNullOrWhiteSpace(inputParam))
    {
        return "{\"status\":\"Error\", \"errorMsg\":\"未传入协议内容（JSON 或文件路径）。\"}";
    }

    string jsonContent = "";
    if (inputParam.Equals("ping", StringComparison.OrdinalIgnoreCase))
    {
        return "{\"status\":\"Success\", \"data\":\"PONG (Simple Mode)\"}";
    }
    
    if (inputParam.StartsWith("param=")) 
    {
        inputParam = inputParam.Substring(6).Trim();
    }

    if (inputParam.StartsWith("{") && inputParam.EndsWith("}"))
    {
        jsonContent = inputParam;
    }
    else if (File.Exists(inputParam))
    {
        jsonContent = File.ReadAllText(inputParam, Encoding.UTF8);
    }
    else
    {
        return "{\"status\":\"Error\", \"errorMsg\":\"无法解析输入: " + inputParam + "\"}";
    }

    var responseObj = new JObject();
    string taskId = "unknown";

    try
    {
        JObject reqObj = JObject.Parse(jsonContent);

        taskId = reqObj["taskId"]?.ToString() ?? "unknown";
        string command = reqObj["command"]?.ToString() ?? "";
        JObject args = reqObj["args"] as JObject ?? new JObject();

        responseObj["taskId"] = taskId;
        
        // ==========================================
        //         路由分发 (RPC Router)
        // ==========================================
        object resultData = null;

        switch (command.ToLowerInvariant())
        {
            case "ping":
                resultData = "pong";
                break;
                
            case "getclipboard":
                resultData = Application.Current.Dispatcher.Invoke(() => Clipboard.GetText());
                break;

            case "setclipboard":
                string txt = args["text"]?.ToString() ?? "";
                Application.Current.Dispatcher.Invoke(() => Clipboard.SetText(txt));
                resultData = true;
                break;

            case "callsubprogram":
                // 核心：调用 Quicker 内部各类子程序 (如我们的 MyOcrSubProgram)
                string spName = args["subProgramName"]?.ToString() ?? "";
                if (string.IsNullOrEmpty(spName)) throw new ArgumentException("调用子程序必须提供 subProgramName 参数。");
                
                var inputDict = new Dictionary<string, object>();
                var spArgs = args["parameters"] as JObject;
                if (spArgs != null)
                {
                    foreach (var prop in spArgs.Properties())
                    {
                        inputDict[prop.Name] = prop.Value.ToObject<object>();
                    }
                }

                // 异步转同步的安全执行方式，防止死锁
                var task = context.RunSpAsync(spName, inputDict);
                var frame = new DispatcherFrame();
                task.ContinueWith(t => frame.Continue = false);
                Dispatcher.PushFrame(frame);
                
                var spResult = task.GetAwaiter().GetResult();
                resultData = spResult; 
                break;

            case "getallactions":
                resultData = BuildAllActionsCsv(context);
                break;

            case "findaction":
                string query = args["query"]?.ToString() ?? "";
                resultData = FindActionIdByTitle(context, query);
                break;

            case "runaction":
                string targetId = args["actionId"]?.ToString() ?? "";
                string actionParam = args["parameter"]?.ToString() ?? "";
                if (string.IsNullOrEmpty(targetId)) throw new ArgumentException("必须提供 actionId");
                
                string starter = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "QuickerStarter.exe");
                System.Diagnostics.Process.Start(starter, $"runaction:{targetId}?{actionParam}");
                resultData = "Action started";
                break;

            default:
                throw new NotSupportedException($"不支持的 command: {command}");
        }

        responseObj["status"] = "Success";
        if (resultData != null)
        {
             responseObj["data"] = JToken.FromObject(resultData);
        }
    }
    catch (Exception ex)
    {
        responseObj["taskId"] = taskId;
        responseObj["status"] = "Error";
        responseObj["errorMsg"] = ex.Message;
    }
    // 直接将结果对象转为 JSON 字符串返回给调用者（通过 QuickerStarter.exe -c120 获取）
    return responseObj.ToString(Formatting.None);
}

// 获取所有动作并构建 CSV 字符串
private static string BuildAllActionsCsv(IStepContext context)
{
    StringBuilder sb = new StringBuilder();

    // 1. 标准反射流程获取 DataService
    var assemblies = AppDomain.CurrentDomain.GetAssemblies();
    var quickerAssembly = assemblies.FirstOrDefault(a => a.GetName().Name == "Quicker");
    if (quickerAssembly == null) return "错误：未找到 Quicker 程序集";

    Type appStateType = quickerAssembly.GetType("Quicker.Domain.AppState");
    if (appStateType == null) return "错误：未找到 AppState 类型";
    
    var dataServiceProp = appStateType.GetProperty("DataService", BindingFlags.Public | BindingFlags.Static);
    object dataService = dataServiceProp.GetValue(null);

    // 2. 准备动态调用
    dynamic dynService = dataService;

    try
    {
        // 3. 获取所有动作
        IEnumerable allActions = dynService.GetAllActionItems();
        
        // 4. 构建 CSV 头部
        sb.AppendLine("动作ID,动作标题,动作描述");

        foreach (object actionItem in allActions)
        {
            dynamic item = actionItem;
            
            string id = item.Id ?? "";
            string title = item.Title ?? "";
            string desc = "";
            
            try { desc = item.Description ?? ""; } catch {}

            string csvId = EscapeCsv(id);
            string csvTitle = EscapeCsv(title);
            string csvDesc = EscapeCsv(desc);

            sb.AppendLine(string.Format("{0},{1},{2}", csvId, csvTitle, csvDesc));
        }
        
        return sb.ToString();
    }
    catch (Exception ex)
    {
        return "获取动作列表出错: " + ex.Message;
    }
}

// CSV 格式转义辅助函数
private static string EscapeCsv(string input)
{
    if (string.IsNullOrEmpty(input)) return "\"\"";
    // 将双引号替换为两个双引号
    string escaped = input.Replace("\"", "\"\"");
    // 移除换行符，避免 Excel 错行
    escaped = escaped.Replace("\r", " ").Replace("\n", " ");
    // 用双引号包裹整个字段
    return "\"" + escaped + "\"";
}

// 根据标题进行模糊搜索返回 ID
private static string FindActionIdByTitle(IStepContext context, string query)
{
    var assemblies = AppDomain.CurrentDomain.GetAssemblies();
    var quickerAssembly = assemblies.FirstOrDefault(a => a.GetName().Name == "Quicker");
    if (quickerAssembly == null) return null;

    Type appStateType = quickerAssembly.GetType("Quicker.Domain.AppState");
    var dataServiceProp = appStateType.GetProperty("DataService", BindingFlags.Public | BindingFlags.Static);
    object dataService = dataServiceProp.GetValue(null);
    dynamic dynService = dataService;

    try
    {
        IEnumerable allActions = dynService.GetAllActionItems();
        foreach (object actionItem in allActions)
        {
            dynamic item = actionItem;
            string title = item.Title ?? "";
            if (title.Contains(query) || query.Contains(title))
            {
                return item.Id;
            }
        }
    }
    catch {}
    return null;
}
