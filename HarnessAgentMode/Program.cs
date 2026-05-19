#pragma warning disable MAAI001
#pragma warning disable OPENAI001

using System.ClientModel.Primitives;
using System.ComponentModel;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI;

var config = new ConfigurationBuilder()
    .AddUserSecrets<Program>()
    .Build();

var endpoint = config["Endpoint"] ?? throw new InvalidOperationException("Endpoint is not set.");
var deploymentName = config["DeploymentName"] ?? throw new InvalidOperationException("DeploymentName is not set.");

const int maxContextWindowTokens = 1_050_000;
const int maxOutputTokens = 128_000;

IChatClient chatClient = new OpenAIClient(
    new BearerTokenPolicy(new AzureCliCredential(), "https://cognitiveservices.azure.com/.default"),
    new OpenAIClientOptions { Endpoint = new Uri(endpoint) })
    .GetChatClient(deploymentName)
    .AsIChatClient();

// 天気を返すツール (execute モードのときに呼ばれる想定)
AITool getWeatherTool = AIFunctionFactory.Create(
    ([Description("地名 (例: 広島, 東京, 品川)")] string location) =>
    {
        Console.WriteLine($"[tool] get_weather: location={location}");
        return location switch
        {
            "広島" => "晴れ、気温 22 度。",
            "東京" => "曇り、気温 18 度。",
            "品川" => "雨、気温 16 度。",
            _ => "情報がありません。",
        };
    },
    name: "get_weather",
    description: "指定した地名の現在の天気を返します。");

// AgentModeProvider + TodoProvider を組み合わせて、plan モードで Todo に計画を積み、
// execute モードで Todo を消化しながら実際に調べる、という挙動を試す
var modeProvider = new AgentModeProvider();
var todoProvider = new TodoProvider();

AIAgent agent = chatClient.AsHarnessAgent(
    maxContextWindowTokens,
    maxOutputTokens,
    new HarnessAgentOptions
    {
        Name = "WeatherPlannerAgent",
        Description = "plan モードで Todo を積み、execute モードで実際に調べるエージェント。",
        AIContextProviders = [ modeProvider, todoProvider ],
        ChatOptions = new ChatOptions
        {
            Instructions =
                """
                あなたは天気を案内するアシスタントです。get_weather ツールが使えます。
                plan モードのときは、ユーザーの質問に答えるために必要な作業を TodoList_Add で 1 タスク 1 地名の形で Todo に積んでください。get_weather は絶対に呼ばないでください。
                execute モードのときは、TodoList_GetRemaining で残タスクを確認し、各タスクに対応する地名で get_weather を呼んだあと TodoList_Complete で消化していってください。すべての Todo が片付いたら、結果を日本語の表にまとめて返してください。
                """,
            Tools = [getWeatherTool],
        },
    });

AgentSession session = await agent.CreateSessionAsync();

var ask = "広島、東京、品川の現在の天気を教えてください。";

Console.WriteLine($"初期モード: {modeProvider.GetMode(session)}");
Console.WriteLine($"=== User (plan): {ask} ===");
var planResp = await agent.RunAsync(ask, session);
Console.WriteLine($"Agent: {planResp.Text}");

// plan モードでどんな Todo が積まれたか覗いてみる
var afterPlan = await todoProvider.GetAllTodosAsync(session);
Console.WriteLine();
Console.WriteLine($"-- plan 後の Todo ({afterPlan.Count} 件) --");
foreach (var item in afterPlan)
{
    Console.WriteLine($"  - [{(item.IsComplete ? "x" : " ")}] {item.Title}");
}
Console.WriteLine();

// プログラム側からモードを切り替える
modeProvider.SetMode(session, "execute");
Console.WriteLine($"モード切替後: {modeProvider.GetMode(session)}");
Console.WriteLine("=== User (execute): さっきの計画に従って実際に調べてください。 ===");
var execResp = await agent.RunAsync("さっきの計画に従って実際に調べてください。", session);
Console.WriteLine($"Agent: {execResp.Text}");

var afterExec = await todoProvider.GetAllTodosAsync(session);
Console.WriteLine();
Console.WriteLine($"-- execute 後の Todo ({afterExec.Count} 件) --");
foreach (var item in afterExec)
{
    Console.WriteLine($"  - [{(item.IsComplete ? "x" : " ")}] {item.Title}");
}
