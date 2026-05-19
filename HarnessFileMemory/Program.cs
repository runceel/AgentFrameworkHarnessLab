#pragma warning disable MAAI001
#pragma warning disable OPENAI001

using System.ClientModel.Primitives;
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

// ファイルメモリ用のフォルダを用意 (毎回クリアしてから始める)
var memoryRoot = Path.Combine(AppContext.BaseDirectory, "memories");
if (Directory.Exists(memoryRoot))
{
    Directory.Delete(memoryRoot, recursive: true);
}
Directory.CreateDirectory(memoryRoot);
var fileStore = new FileSystemAgentFileStore(memoryRoot);

AIAgent agent = chatClient.AsHarnessAgent(
    maxContextWindowTokens,
    maxOutputTokens,
    new HarnessAgentOptions
    {
        Name = "MemoryAgent",
        Description = "ファイルメモリを使うエージェント。",
        AIContextProviders =
        [
            new FileMemoryProvider(fileStore),
        ],
        ChatOptions = new ChatOptions
        {
            Instructions =
                """
                あなたはユーザーの好みを記録するアシスタントです。
                ユーザーから情報を教えられたら FileMemory_SaveFile で記録してください。
                ファイル名は user_profile.md にしてください。
                何かを聞かれたら、まず FileMemory_ListFiles と FileMemory_ReadFile で
                既存のメモを確認してから答えてください。回答は日本語で。
                """,
        },
    });

AgentSession session = await agent.CreateSessionAsync();

string[] turns =
[
    "私は広島出身で、好きな食べ物はお好み焼きです。覚えておいてください。",
    "私の好きな食べ物を覚えていますか？",
];

foreach (var turn in turns)
{
    Console.WriteLine($"=== User: {turn} ===");
    var response = await agent.RunAsync(turn, session);
    Console.WriteLine($"Agent: {response.Text}");
    Console.WriteLine();
}

Console.WriteLine("--- 保存されたメモリファイル ---");
foreach (var file in Directory.EnumerateFiles(memoryRoot, "*", SearchOption.AllDirectories))
{
    var rel = Path.GetRelativePath(memoryRoot, file);
    Console.WriteLine($"[{rel}]");
    Console.WriteLine(File.ReadAllText(file));
    Console.WriteLine();
}
