#pragma warning disable MAAI001
#pragma warning disable OPENAI001

using System.ClientModel.Primitives;
using System.ComponentModel;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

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

// 危険めなツールに見立てて、承認が必要な ApprovalRequiredAIFunction でラップする
AITool deployTool = new ApprovalRequiredAIFunction(
    AIFunctionFactory.Create(
        ([Description("環境名 (例: prod)")] string environment) =>
        {
            Console.WriteLine($"[tool] deploy: environment={environment}");
            return $"{environment} 環境へのデプロイが完了しました。";
        },
        name: "deploy",
        description: "指定した環境にデプロイします。"));

// HarnessAgent を作ったあと、AsBuilder().UseToolApproval() で承認ミドルウェアを差し込む
AIAgent agent = chatClient
    .AsHarnessAgent(
        maxContextWindowTokens,
        maxOutputTokens,
        new HarnessAgentOptions
        {
            Name = "DeployAgent",
            Description = "デプロイ操作を実行するエージェント。",
            ChatOptions = new ChatOptions
            {
                Instructions = "あなたはデプロイ担当アシスタントです。ユーザーから依頼されたら deploy ツールを呼んでください。回答は日本語で。",
                Tools = [deployTool],
            },
        })
    .AsBuilder()
    .UseToolApproval()
    .Build();

AgentSession session = await agent.CreateSessionAsync();

// 1 回目: 承認要求が来るので、AlwaysApproveTool で「今後はこのツールは聞かないで」と返す
Console.WriteLine("=== User: prod 環境にデプロイしてください。 ===");
var response = await agent.RunAsync("prod 環境にデプロイしてください。", session);
var approvalRequests = response.Messages
    .SelectMany(m => m.Contents)
    .OfType<ToolApprovalRequestContent>()
    .ToList();

while (approvalRequests.Count > 0)
{
    var replies = approvalRequests.Select(req =>
    {
        var toolName = ((FunctionCallContent)req.ToolCall).Name;
        Console.WriteLine($"[承認] {toolName} を承認します (今後同じツールは自動承認)");
        // 「次回からこのツールは聞かないで」ルールを記録
        var always = req.CreateAlwaysApproveToolResponse();
        return new ChatMessage(ChatRole.User, [always]);
    }).ToList();

    response = await agent.RunAsync(replies, session);
    approvalRequests = response.Messages
        .SelectMany(m => m.Contents)
        .OfType<ToolApprovalRequestContent>()
        .ToList();
}

Console.WriteLine($"Agent: {response.Text}");
Console.WriteLine();

// 2 回目: ルールが効いて承認要求は来ない想定
Console.WriteLine("=== User: staging 環境にもデプロイしてください。 ===");
var response2 = await agent.RunAsync("staging 環境にもデプロイしてください。", session);
var approvalRequests2 = response2.Messages
    .SelectMany(m => m.Contents)
    .OfType<ToolApprovalRequestContent>()
    .ToList();
Console.WriteLine($"承認要求の数: {approvalRequests2.Count}");
Console.WriteLine($"Agent: {response2.Text}");
