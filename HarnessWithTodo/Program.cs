#pragma warning disable MAAI001 // Microsoft.Agents.AI.Harness と TodoProvider は実験的機能
#pragma warning disable OPENAI001 // OpenAIClient の BearerTokenPolicy オーバーロードは実験的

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

// 都市の気温を取得するツール
AITool getTemperatureTool = AIFunctionFactory.Create(
    ([Description("都市名 (例: 広島, 東京, 品川)")] string city) =>
    {
        Console.WriteLine($"[tool] get_temperature: city={city}");
        return city switch
        {
            "広島" => 22,
            "東京" => 18,
            "品川" => 19,
            _ => 0,
        };
    },
    name: "get_temperature",
    description: "指定した都市の現在の気温 (度) を返します。");

// HarnessAgent に TodoProvider を組み込む
AIAgent agent = chatClient.AsHarnessAgent(
    maxContextWindowTokens,
    maxOutputTokens,
    new HarnessAgentOptions
    {
        Name = "TempAgent",
        Description = "都市の気温を調べて比較するエージェント。",
        AIContextProviders =
        [
            new TodoProvider(),
        ],
        ChatOptions = new ChatOptions
        {
            Instructions =
                """
                あなたは都市の気温を調べて比較するアシスタントです。
                ユーザーから複数都市の比較を頼まれたら、まず TodoList_Add で
                各都市の気温取得タスクを作り、それぞれ取得しながら
                TodoList_Complete で消化していってください。
                最後に結果を日本語で要約してください。
                """,
            Tools = [getTemperatureTool],
        },
    });

AgentSession session = await agent.CreateSessionAsync();

var question =
    "広島と東京と品川の気温を調べて、気温が高い順に並べて教えてください。";

Console.WriteLine($"=== User: {question} ===");
var response = await agent.RunAsync(question, session);
Console.WriteLine($"Agent: {response.Text}");

// 終わったあとに残った Todo を確認 (空になっているはず)
var todoProvider = agent.GetService<TodoProvider>();
if (todoProvider is not null)
{
    var remaining = await todoProvider.GetRemainingTodosAsync(session);
    var all = await todoProvider.GetAllTodosAsync(session);
    Console.WriteLine();
    Console.WriteLine($"残 Todo: {remaining.Count} / 全 Todo: {all.Count}");
    foreach (var item in all)
    {
        Console.WriteLine($"  - [{(item.IsComplete ? "x" : " ")}] {item.Title}");
    }
}
