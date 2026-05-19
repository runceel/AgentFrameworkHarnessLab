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

// 共有ファイルフォルダを準備 (前回の出力をクリアしてからサンプル CSV を 1 個用意)
var dataFolder = Path.Combine(AppContext.BaseDirectory, "data");
if (Directory.Exists(dataFolder))
{
    Directory.Delete(dataFolder, recursive: true);
}
Directory.CreateDirectory(dataFolder);

File.WriteAllText(Path.Combine(dataFolder, "sales.csv"),
    """
    city,sales
    広島,1200
    東京,3400
    品川,800
    """);

var fileStore = new FileSystemAgentFileStore(dataFolder);

AIAgent agent = chatClient.AsHarnessAgent(
    maxContextWindowTokens,
    maxOutputTokens,
    new HarnessAgentOptions
    {
        Name = "DataAgent",
        Description = "共有フォルダのファイルにアクセスするエージェント。",
        AIContextProviders =
        [
            new FileAccessProvider(fileStore),
        ],
        ChatOptions = new ChatOptions
        {
            Instructions =
                """
                あなたはデータ分析アシスタントです。
                FileAccess_ListFiles と FileAccess_ReadFile で入力ファイルを読み取り、
                分析した結果を FileAccess_SaveFile で summary.md に書き出してください。
                回答は日本語で。
                """,
        },
    });

AgentSession session = await agent.CreateSessionAsync();

var question = "sales.csv の内容を読んで、売上が多い都市の順に並べた要約を summary.md として保存してください。";
Console.WriteLine($"=== User: {question} ===");
var response = await agent.RunAsync(question, session);
Console.WriteLine($"Agent: {response.Text}");

Console.WriteLine();
Console.WriteLine("--- 共有フォルダの中身 ---");
foreach (var file in Directory.EnumerateFiles(dataFolder, "*", SearchOption.AllDirectories))
{
    var rel = Path.GetRelativePath(dataFolder, file);
    Console.WriteLine($"[{rel}]");
    Console.WriteLine(File.ReadAllText(file));
    Console.WriteLine();
}
