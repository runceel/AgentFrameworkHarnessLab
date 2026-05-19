#pragma warning disable MAAI001 // Microsoft.Agents.AI.Harness は実験的機能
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

// 天気を返す簡単なツール
AITool getWeatherTool = AIFunctionFactory.Create(
    ([Description("地名 (例: 広島, 東京)")] string location) =>
    {
        Console.WriteLine($"[tool] get_weather: location={location}");
        return location switch
        {
            "広島" => "晴れ、気温 22 度。",
            "東京" => "曇り、気温 18 度。",
            _ => "情報がありません。",
        };
    },
    name: "get_weather",
    description: "指定した地名の現在の天気を返します。");

AIAgent agent = chatClient.AsHarnessAgent(
    maxContextWindowTokens,
    maxOutputTokens,
    new HarnessAgentOptions
    {
        Name = "WeatherAgent",
        Description = "ツールを使って各地の天気を答えるエージェント。",
        ChatOptions = new ChatOptions
        {
            Instructions = "あなたは天気を案内するアシスタントです。" +
                "ユーザーから地名を聞かれたら get_weather ツールを使って天気を取得し、" +
                "結果を日本語で簡潔に伝えてください。",
            Tools = [getWeatherTool],
        },
    });

AgentSession session = await agent.CreateSessionAsync();

string[] questions =
[
    "広島の天気を教えて。",
    "東京は？",
];

foreach (var question in questions)
{
    Console.WriteLine($"=== User: {question} ===");
    var response = await agent.RunAsync(question, session);
    Console.WriteLine($"Agent: {response.Text}");
    Console.WriteLine();
}
