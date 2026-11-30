using System.Text.Json.Nodes;
using RossWright.MetalCommand;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.Mcp.Cli.Commands;

public abstract class McpToolCommand(DodaluBoardMcpFacade facade) : ICommand
{
    protected DodaluBoardMcpFacade Facade { get; } = facade;

    public abstract Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken);

    protected async Task<CommandResult> InvokeAsync(
        IConsole console,
        string toolName,
        JsonObject arguments,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        try
        {
            var result = await Facade.InvokeToolAsync(toolName, arguments);
            console.DumpJson(result.ToJsonString());
            return CommandResult.Ok();
        }
        catch (Exception ex)
        {
            console.WriteErrorLine(ex.Message);
            return CommandResult.Fail(ex.Message);
        }
    }

    protected static JsonObject Args() => new();

    protected static void Set(JsonObject args, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            args[name] = value;
        }
    }

    protected static void SetInt(JsonObject args, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (!int.TryParse(value, out var number))
        {
            throw new InvalidOperationException($"{name} must be an integer.");
        }

        args[name] = number;
    }

    protected static void SetCsv(JsonObject args, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var items = value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToArray();
        if (items.Length == 0)
        {
            return;
        }

        var array = new JsonArray();
        foreach (var item in items)
        {
            array.Add(item);
        }

        args[name] = array;
    }
}
