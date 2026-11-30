using RossWright.MetalCommand;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.Mcp.Cli.Commands;

[Command("Project", "project", "use-project",
    HelpBrief = "Set the active Dodalu project root in session context",
    Category = "Context")]
public sealed class ProjectCommand(ICommandExecutor executor) : ICommand
{
    [Arg(IsRequired = true, AllowNamed = true, HelpDetail = "Absolute path to a folder that already contains dodalu.json")]
    public string Path { get; set; } = "";

    public Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        var projectRoot = DodaluProjectLocator.RequireExistingDodaluProject(Path);
        executor.Context["project"] = projectRoot;
        console.WriteLine($"project = {projectRoot}");
        return Task.FromResult(CommandResult.Ok());
    }
}

[Command("Card", "card", "use-card",
    HelpBrief = "Set the active card id in session context",
    Category = "Context")]
public sealed class CardCommand(ICommandExecutor executor) : ICommand
{
    [Arg(IsRequired = true, AllowNamed = true, HelpDetail = "Card id")]
    public string Id { get; set; } = "";

    public Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Id))
        {
            console.WriteErrorLine("Id is required.");
            return Task.FromResult(CommandResult.Fail("Id is required."));
        }

        executor.Context["card"] = Id.Trim();
        console.WriteLine($"card = {executor.Context["card"]}");
        return Task.FromResult(CommandResult.Ok());
    }
}

[Command("Context", "context", "ctx",
    HelpBrief = "Print the current session context dictionary",
    Category = "Context")]
public sealed class ContextCommand(ICommandExecutor executor) : ICommand
{
    public Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        if (executor.Context.Count == 0)
        {
            console.WriteLine("(empty)");
            return Task.FromResult(CommandResult.Ok());
        }

        foreach (var pair in executor.Context.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            console.WriteLine($"{pair.Key} = {pair.Value}");
        }

        return Task.FromResult(CommandResult.Ok());
    }
}

[Command("ClearContext", "clear-context",
    HelpBrief = "Clear one context key, or all keys when none is specified",
    Category = "Context")]
public sealed class ClearContextCommand(ICommandExecutor executor) : ICommand
{
    [Arg(AllowNamed = true, HelpDetail = "Optional key to clear. Omit to clear all context.")]
    public string? Key { get; set; }

    public Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Key))
        {
            executor.Context.Clear();
            console.WriteLine("Cleared all context.");
            return Task.FromResult(CommandResult.Ok());
        }

        if (executor.Context.Remove(Key))
        {
            console.WriteLine($"Cleared {Key}.");
            return Task.FromResult(CommandResult.Ok());
        }

        console.WriteLine($"No context key '{Key}'.");
        return Task.FromResult(CommandResult.Ok());
    }
}
