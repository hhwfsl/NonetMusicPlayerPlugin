using System.Text.Json;
using NonetMusicPlayer.Core.Plugins;

namespace NonetMusicPlayerPlugin;

/// <summary>开发期调用宿主 API 验证清单；声明式插件的运行入口仍由 manifest/page 指定。</summary>
public static class PluginDefinition
{
    public static PluginManifest Read(Stream source)
    {
        var manifest = JsonSerializer.Deserialize<PluginManifest>(source, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Empty plugin manifest.");
        manifest.Validate(); PluginRepository.Validate(manifest.RepositoryOwner, manifest.RepositoryName); return manifest;
    }
}


/// <summary>通用 Hello World 后端；页面内容/动作由 JSON 定义，不依赖具体宿主控件。</summary>
public sealed class HelloWorld : INonetExtension, INonetRuntimeAware
{
    private PluginRuntimeContext? _runtime;
    private bool _canQueryCommands;
    private string? _pendingCatalog;
    public void AttachRuntime(PluginRuntimeContext context) => _runtime = context;
    private readonly ExtensionFrame _frame = new() { State = new() { ["count"] = 0, ["greeting"] = "Hello, Nonet!" } };
    public ValueTask<ExtensionFrame> InitializeAsync(ExtensionInitialization initialization, CancellationToken cancellationToken)
    {
        _runtime?.Log("Hello World initialized.");
        _canQueryCommands = initialization.Capabilities.Contains("commands.v1");
        _frame.State["navigation"] = "";
        var config = System.Text.Json.Nodes.JsonNode.Parse(initialization.Configuration);
        _frame.State["greeting"] = config?["greeting"]?.GetValue<string>() ?? "Hello, Nonet!"; return ValueTask.FromResult(_frame);
    }
    public ValueTask<ExtensionFrame> InvokeAsync(ExtensionInvocation invocation, CancellationToken cancellationToken)
    {
        if (invocation.Action == "greet") { _frame.State["count"] = _frame.State["count"]!.GetValue<int>() + 1; _frame.Revision++; }
        if (invocation.Action == "inspect-commands")
        {
            // 目录按宿主和授权动态过滤。仅在用户点击时查询，旧宿主仍可使用原来的问候动作。
            cancellationToken.ThrowIfCancellationRequested();
            _frame.Revision++;
            _frame.Requests.Clear();
            if (_canQueryCommands)
            {
                _pendingCatalog = Guid.NewGuid().ToString("N");
                _frame.Requests.Add(new(_pendingCatalog, "catalog", new()));
            }
            else _frame.State["navigation"] = "当前宿主未提供命令目录。";
        }
        return ValueTask.FromResult(_frame);
    }
    public ValueTask<ExtensionFrame> SyncAsync(CancellationToken cancellationToken) => ValueTask.FromResult(_frame);
    public ValueTask<ExtensionFrame> CompleteAsync(string requestId, System.Text.Json.Nodes.JsonObject result, CancellationToken cancellationToken)
    {
        // 只处理当前请求，避免重复刷新时上一轮结果覆盖新状态。
        if (_pendingCatalog != requestId) return ValueTask.FromResult(_frame);
        _pendingCatalog = null;
        _frame.Requests.Clear();
        var operations = result["commands"] is System.Text.Json.Nodes.JsonArray commands
            ? commands.OfType<System.Text.Json.Nodes.JsonObject>()
                .Select(item => item["operation"]?.GetValue<string>())
                .Where(name => name is "settings.open" or "settings.back" or "navigate").Distinct().Order().ToArray()
            : [];
        _frame.State["navigation"] = operations.Length == 0
            ? "当前没有可用的设置导航命令。"
            : "可用导航命令：" + string.Join("、", operations);
        _frame.Revision++;
        return ValueTask.FromResult(_frame);
    }
    public ValueTask<ExtensionFrame> EventAsync(ExtensionEvent value, CancellationToken cancellationToken) => ValueTask.FromResult(_frame);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
