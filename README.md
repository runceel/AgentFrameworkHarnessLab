# AgentFrameworkHarnessLab

Microsoft Agent Framework の実験的拡張パッケージ `Microsoft.Agents.AI.Harness` を試すためのサンプルソリューションです。

紹介記事はこちらにあります。

https://zenn.dev/microsoft/articles/agent-framework-harness-intro

## プロジェクト一覧

| プロジェクト | 内容 |
| --- | --- |
| `HelloHarness` | 素の `HarnessAgent` を動かす最小サンプル |
| `HarnessWithTodo` | `HarnessAgent` + `TodoProvider` でタスクを積みながら処理 |
| `HarnessAgentMode` | `AgentModeProvider` + `TodoProvider` で plan / execute モードを切り替える |
| `HarnessFileMemory` | `FileMemoryProvider` でセッション内のファイルベース長期記憶 |
| `HarnessFileAccess` | `FileAccessProvider` で共有フォルダのデータ I/O |
| `HarnessSubAgents` | `SubAgentsProvider` でサブエージェントへ仕事を委譲 |
| `HarnessToolApproval` | `UseToolApproval` でツール承認に「次回は聞かない」を足す |

## 動かし方

.NET 10 が必要です。事前に Azure CLI でサインインしておいてください。

```
az login
```

各プロジェクトで Azure AI Foundry のエンドポイントとデプロイ名を User Secrets に設定します。

```
cd HelloHarness
dotnet user-secrets set "Endpoint" "<Foundry のエンドポイント URL>"
dotnet user-secrets set "DeploymentName" "<モデルのデプロイ名>"
```

そのまま `dotnet run` で起動できます。

```
dotnet run
```

## 必要なロール

Azure AI Foundry のエンドポイントに対してチャット呼び出しが出来るロールが必要です。例えば `Cognitive Services OpenAI User` をユーザーに割り当てておくと動きます。
