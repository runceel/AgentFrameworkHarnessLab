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

// サブエージェント: 都市の気温を返すだけのエージェント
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
    description: "指定した都市の気温 (度) を返します。");

AIAgent temperatureAgent = chatClient.AsHarnessAgent(
    maxContextWindowTokens,
    maxOutputTokens,
    new HarnessAgentOptions
    {
        Name = "TemperatureAgent",
        Description = "都市名を 1 つもらって、その気温 (度) を整数で答えるエージェント。",
        ChatOptions = new ChatOptions
        {
            Instructions = "あなたは気温を答えるアシスタントです。get_temperature ツールで気温を取得して、数字だけ簡潔に答えてください。",
            Tools = [getTemperatureTool],
        },
    });

// 親エージェント: SubAgentsProvider 経由でサブエージェントに仕事を投げる
AIAgent parentAgent = chatClient.AsHarnessAgent(
    maxContextWindowTokens,
    maxOutputTokens,
    new HarnessAgentOptions
    {
        Name = "Coordinator",
        Description = "複数都市の気温取得をサブエージェントに委譲するコーディネーター。",
        AIContextProviders =
        [
            new SubAgentsProvider([ temperatureAgent ]),
        ],
        ChatOptions = new ChatOptions
        {
            Instructions =
                """
                あなたはコーディネーターです。
                複数都市の気温を聞かれたら、TemperatureAgent に SubAgents_StartTask で 1 都市ずつタスクを投げて、
                SubAgents_WaitForFirstCompletion と SubAgents_GetTaskResults で結果を集めてから、
                日本語で表形式に整理して答えてください。終わったタスクは SubAgents_ClearCompletedTask で片付けてください。
                """,
        },
    });

AgentSession session = await parentAgent.CreateSessionAsync();
var question = "広島、東京、品川の現在の気温を表で教えてください。";
Console.WriteLine($"=== User: {question} ===");
var response = await parentAgent.RunAsync(question, session);
Console.WriteLine($"Agent: {response.Text}");
