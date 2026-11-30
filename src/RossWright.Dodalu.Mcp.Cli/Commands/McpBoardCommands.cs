using System.Text.Json.Nodes;
using RossWright.MetalCommand;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.Mcp.Cli.Commands;

[Command("GetBoard", "get-board",
    HelpBrief = "Read the full Dodalu Board JSON (dodalu_get_board)",
    Category = "MCP")]
public sealed class GetBoardCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        var args = Args();
        Set(args, "projectRoot", ProjectRoot);
        return InvokeAsync(console, "dodalu_get_board", args, cancellationToken);
    }
}

[Command("ListCards", "list-cards",
    HelpBrief = "List cards, optionally filtered by stage (dodalu_list_cards)",
    Category = "MCP")]
public sealed class ListCardsCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    // Declared before ProjectRoot so `list-cards to-do` still uses project context.
    [Arg(AllowNamed = true, HelpDetail = "Optional stage filter")]
    public string? Stage { get; set; }

    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        var args = Args();
        Set(args, "projectRoot", ProjectRoot);
        Set(args, "stage", Stage);
        return InvokeAsync(console, "dodalu_list_cards", args, cancellationToken);
    }
}

[Command("CreateCard", "create-card",
    HelpBrief = "Create one card (dodalu_create_card)",
    Category = "MCP")]
public sealed class CreateCardCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    [Arg(IsRequired = true, AllowNamed = true, HelpDetail = "Card title")]
    public string Title { get; set; } = "";

    [Arg(AllowNamed = true, HelpDetail = "Stage id")]
    public string? Stage { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Card order (integer)")]
    public string? Order { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Card summary")]
    public string? Summary { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Backing document relative path")]
    public string? BackingDoc { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Comma-separated tag ids or titles")]
    public string? Tags { get; set; }

    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        try
        {
            var args = Args();
            Set(args, "projectRoot", ProjectRoot);
            Set(args, "title", Title);
            Set(args, "stage", Stage);
            SetInt(args, "order", Order);
            Set(args, "summary", Summary);
            Set(args, "backingDoc", BackingDoc);
            SetCsv(args, "tags", Tags);
            return InvokeAsync(console, "dodalu_create_card", args, cancellationToken);
        }
        catch (Exception ex)
        {
            console.WriteErrorLine(ex.Message);
            return Task.FromResult(CommandResult.Fail(ex.Message));
        }
    }
}

[Command("UpdateCard", "update-card",
    HelpBrief = "Update fields on one card (dodalu_update_card)",
    Category = "MCP")]
public sealed class UpdateCardCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "card",
        HelpDetail = "Card id (falls back to context key 'card')")]
    public string Id { get; set; } = "";

    [Arg(AllowNamed = true, HelpDetail = "Card title")]
    public string? Title { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Stage id")]
    public string? Stage { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Card order (integer)")]
    public string? Order { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Card summary")]
    public string? Summary { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Backing document relative path")]
    public string? BackingDoc { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Replace tags (comma-separated ids or titles)")]
    public string? Tags { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Add tags (comma-separated ids or titles)")]
    public string? AddTags { get; set; }

    [Arg(AllowNamed = true, HelpDetail = "Remove tags (comma-separated ids or titles)")]
    public string? RemoveTags { get; set; }

    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        try
        {
            var args = Args();
            Set(args, "projectRoot", ProjectRoot);
            Set(args, "id", Id);
            Set(args, "title", Title);
            Set(args, "stage", Stage);
            SetInt(args, "order", Order);
            Set(args, "summary", Summary);
            Set(args, "backingDoc", BackingDoc);
            SetCsv(args, "tags", Tags);
            SetCsv(args, "addTags", AddTags);
            SetCsv(args, "removeTags", RemoveTags);
            return InvokeAsync(console, "dodalu_update_card", args, cancellationToken);
        }
        catch (Exception ex)
        {
            console.WriteErrorLine(ex.Message);
            return Task.FromResult(CommandResult.Fail(ex.Message));
        }
    }
}

[Command("ListTags", "list-tags",
    HelpBrief = "List project tags (dodalu_list_tags)",
    Category = "MCP")]
public sealed class ListTagsCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        var args = Args();
        Set(args, "projectRoot", ProjectRoot);
        return InvokeAsync(console, "dodalu_list_tags", args, cancellationToken);
    }
}

[Command("MoveCard", "move-card",
    HelpBrief = "Move a card to another stage (dodalu_move_card)",
    Category = "MCP")]
public sealed class MoveCardCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    // Stage before Id so `move-card in-progress` works when card context is set.
    [Arg(IsRequired = true, AllowNamed = true, HelpDetail = "Target stage id")]
    public string Stage { get; set; } = "";

    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "card",
        HelpDetail = "Card id (falls back to context key 'card')")]
    public string Id { get; set; } = "";

    [Arg(AllowNamed = true, HelpDetail = "Card order (integer)")]
    public string? Order { get; set; }

    [Arg(AllowNamed = true, ValidValues = ["append", "prepend", "preserve"],
        HelpDetail = "Placement: append, prepend, or preserve")]
    public string? Placement { get; set; }

    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        try
        {
            var args = Args();
            Set(args, "projectRoot", ProjectRoot);
            Set(args, "id", Id);
            Set(args, "stage", Stage);
            SetInt(args, "order", Order);
            Set(args, "placement", Placement);
            return InvokeAsync(console, "dodalu_move_card", args, cancellationToken);
        }
        catch (Exception ex)
        {
            console.WriteErrorLine(ex.Message);
            return Task.FromResult(CommandResult.Fail(ex.Message));
        }
    }
}

[Command("ValidateBoard", "validate-board",
    HelpBrief = "Validate the Dodalu Board (dodalu_validate_board)",
    Category = "MCP")]
public sealed class ValidateBoardCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        var args = Args();
        Set(args, "projectRoot", ProjectRoot);
        return InvokeAsync(console, "dodalu_validate_board", args, cancellationToken);
    }
}

[Command("EnsureCardDocument", "ensure-card-document",
    HelpBrief = "Ensure a card backing Markdown document exists (dodalu_ensure_card_document)",
    Category = "MCP")]
public sealed class EnsureCardDocumentCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "card",
        HelpDetail = "Card id (falls back to context key 'card')")]
    public string CardId { get; set; } = "";

    [Arg(IsRequired = true, AllowNamed = true, ContextKey = "project",
        HelpDetail = "Dodalu project root (falls back to context key 'project')")]
    public string ProjectRoot { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        var args = Args();
        Set(args, "projectRoot", ProjectRoot);
        Set(args, "cardId", CardId);
        return InvokeAsync(console, "dodalu_ensure_card_document", args, cancellationToken);
    }
}

[Command("ListOpenProjects", "list-open-projects",
    HelpBrief = "List projects registered as open by desktop app instances",
    Category = "MCP")]
public sealed class ListOpenProjectsCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        return InvokeAsync(console, "dodalu_list_open_projects", Args(), cancellationToken);
    }
}

[Command("FindProject", "find-project",
    HelpBrief = "Walk up from a path to find a .dodalu workspace",
    Category = "MCP")]
public sealed class FindProjectCommand(DodaluBoardMcpFacade facade) : McpToolCommand(facade)
{
    [Arg(IsRequired = true, AllowNamed = true, HelpDetail = "Starting file or directory path")]
    public string Path { get; set; } = "";

    public override Task<CommandResult> ExecuteAsync(IConsole console, CancellationToken cancellationToken)
    {
        var args = Args();
        Set(args, "path", Path);
        return InvokeAsync(console, "dodalu_find_project", args, cancellationToken);
    }
}
