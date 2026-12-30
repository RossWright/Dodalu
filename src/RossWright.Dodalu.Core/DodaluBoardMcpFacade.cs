using System.Text.Json;
using System.Text.Json.Nodes;
using RossWright.MetalChain;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.Core;

public sealed class DodaluBoardMcpFacade
{
    private readonly IMediator _mediator;
    private readonly CardBackingDocumentService _documents;
    private readonly DodaluProjectCatalog _catalog;
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: true);

    public DodaluBoardMcpFacade(
        IMediator mediator,
        CardBackingDocumentService documents,
        DodaluProjectCatalog catalog)
    {
        _mediator = mediator;
        _documents = documents;
        _catalog = catalog;
    }

    public async Task<JsonObject> InvokeToolAsync(string name, JsonObject arguments)
    {
        return name switch
        {
            "dodalu_get_board" => await GetBoardAsync(arguments),
            "dodalu_list_cards" => await ListCardsAsync(arguments),
            "dodalu_list_tags" => await ListTagsAsync(arguments),
            "dodalu_create_card" => await CreateCardAsync(arguments),
            "dodalu_update_card" => await UpdateCardAsync(arguments),
            "dodalu_move_card" => await MoveCardAsync(arguments),
            "dodalu_put_cards_in_bucket" => await PutCardsInBucketAsync(arguments),
            "dodalu_delete_bucket" => await DeleteBucketAsync(arguments),
            "dodalu_validate_board" => await ValidateBoardAsync(arguments),
            "dodalu_ensure_card_document" => await EnsureCardDocumentAsync(arguments),
            "dodalu_list_open_projects" => await ListOpenProjectsAsync(),
            "dodalu_find_project" => FindProject(arguments),
            "dodalu_get_card_effort" => await GetCardEffortAsync(arguments),
            "dodalu_set_card_initial_estimate" => await SetCardInitialEstimateAsync(arguments),
            "dodalu_add_work_entry" => await AddWorkEntryAsync(arguments),
            "dodalu_update_work_entry" => await UpdateWorkEntryAsync(arguments),
            "dodalu_delete_work_entry" => await DeleteWorkEntryAsync(arguments),
            "dodalu_list_card_attachments" => await ListCardAttachmentsAsync(arguments),
            "dodalu_add_card_attachment" => await AddCardAttachmentAsync(arguments),
            "dodalu_remove_card_attachment" => await RemoveCardAttachmentAsync(arguments),
            "dodalu_list_card_notes" => await ListCardNotesAsync(arguments),
            "dodalu_add_card_note" => await AddCardNoteAsync(arguments),
            _ => throw new InvalidOperationException($"Unknown tool '{name}'.")
        };
    }

    private async Task<JsonObject> GetBoardAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var result = await _mediator.Send(new GetBoardRequest(projectRoot));
        return new JsonObject
        {
            ["projectRoot"] = result.ProjectRoot,
            ["boardPath"] = result.BoardPath,
            ["board"] = JsonSerializer.SerializeToNode(result.Board, _json)
        };
    }

    private async Task<JsonObject> ListCardsAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var stage = arguments["stage"]?.GetValue<string>();
        var parent = ParseOptionalParent(arguments);
        if (parent is not null && !string.IsNullOrWhiteSpace(stage))
        {
            throw new InvalidOperationException("list_cards accepts stage or parent, not both.");
        }

        var includeContained = arguments["includeContained"]?.GetValue<bool>() == true;
        var result = await _mediator.Send(new ListCardsRequest(
            projectRoot,
            stage,
            parent,
            includeContained));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["count"] = result.Count,
            ["cards"] = JsonSerializer.SerializeToNode(result.Cards, _json)
        };
    }

    private async Task<JsonObject> ListTagsAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var board = await _mediator.Send(new GetBoardRequest(projectRoot));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["count"] = board.Board.Tags.Count,
            ["tags"] = JsonSerializer.SerializeToNode(board.Board.Tags, _json)
        };
    }

    private async Task<JsonObject> CreateCardAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var input = ParseCardInput(arguments);
        var result = await _mediator.Send(new CreateCardRequest(projectRoot, input));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["created"] = result.Created,
            ["card"] = JsonSerializer.SerializeToNode(result.Card, _json)
        };
    }

    private async Task<JsonObject> UpdateCardAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var input = ParseCardInput(arguments);
        var result = await _mediator.Send(new UpdateCardRequest(projectRoot, input));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["updated"] = result.Updated,
            ["card"] = JsonSerializer.SerializeToNode(result.Card, _json)
        };
    }

    private async Task<JsonObject> MoveCardAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var id = RequiredString(arguments, "id");
        var parent = ParseOptionalParent(arguments);
        var stage = arguments["stage"]?.GetValue<string>();
        if (parent is not null && !string.IsNullOrWhiteSpace(stage))
        {
            throw new InvalidOperationException(
                "move_card accepts stage or parent, not both.");
        }

        if (parent is null && string.IsNullOrWhiteSpace(stage))
        {
            throw new InvalidOperationException(
                "move_card requires stage or parent.");
        }

        var order = arguments["order"]?.GetValue<int>();
        var placement = ParsePlacement(arguments["placement"]?.GetValue<string>());

        if (parent is not null
            && string.Equals(parent.Type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            var beforeCardId = ResolveBeforeCardIdForPlacement(
                await _mediator.Send(new GetBoardRequest(projectRoot)),
                parent,
                id,
                placement,
                order);
            var moved = await _mediator.Send(new MoveCardsToParentRequest(
                projectRoot,
                [id],
                parent,
                beforeCardId));
            if (moved.MovedCount == 0)
            {
                return new JsonObject
                {
                    ["projectRoot"] = projectRoot,
                    ["moved"] = false,
                    ["message"] = "Card is already in that position."
                };
            }

            var board = await _mediator.Send(new GetBoardRequest(projectRoot));
            var card = DodaluBoardRules.FindCard(board.Board, id);
            return new JsonObject
            {
                ["projectRoot"] = projectRoot,
                ["moved"] = true,
                ["card"] = JsonSerializer.SerializeToNode(card, _json)
            };
        }

        var targetStage = parent is not null ? parent.Id : stage!;
        var result = await _mediator.Send(new MoveCardStageRequest(
            projectRoot,
            id,
            targetStage,
            Order: order,
            Placement: placement));

        if (!result.Moved)
        {
            return new JsonObject
            {
                ["projectRoot"] = projectRoot,
                ["moved"] = false,
                ["message"] = result.Message
            };
        }

        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["moved"] = true,
            ["card"] = JsonSerializer.SerializeToNode(result.Card, _json)
        };
    }

    private async Task<JsonObject> PutCardsInBucketAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var title = RequiredString(arguments, "title");
        var cardIds = ParseStringArray(arguments, "cardIds")
            ?? throw new InvalidOperationException("cardIds is required.");
        if (cardIds.Count == 0)
        {
            throw new InvalidOperationException("cardIds must include at least one card.");
        }

        var tags = ParseStringArray(arguments, "tags");
        var result = await _mediator.Send(new PutCardsInBucketRequest(
            projectRoot,
            cardIds,
            title,
            tags));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["created"] = result.Created,
            ["bucket"] = JsonSerializer.SerializeToNode(result.Bucket, _json),
            ["childIds"] = JsonSerializer.SerializeToNode(result.ChildIds, _json)
        };
    }

    private async Task<JsonObject> DeleteBucketAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var bucketId = RequiredString(arguments, "id");
        var disposition = ParseBucketDisposition(arguments["disposition"]?.GetValue<string>());
        var targetStage = arguments["targetStage"]?.GetValue<string>();
        if (disposition == BucketChildDisposition.MoveToStage
            && string.IsNullOrWhiteSpace(targetStage))
        {
            throw new InvalidOperationException(
                "delete_bucket with disposition 'move' requires targetStage.");
        }

        var result = await _mediator.Send(new DeleteBucketRequest(
            projectRoot,
            bucketId,
            disposition,
            targetStage));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["deleted"] = result.Deleted,
            ["bucketId"] = result.BucketId
        };
    }

    private async Task<JsonObject> ValidateBoardAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var result = await _mediator.Send(new ValidateBoardRequest(projectRoot));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["ok"] = result.Ok,
            ["findingCount"] = result.FindingCount,
            ["findings"] = JsonSerializer.SerializeToNode(result.Findings, _json)
        };
    }

    private async Task<JsonObject> EnsureCardDocumentAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var cardId = RequiredString(arguments, "cardId");
        var result = await _documents.EnsureAndReadAsync(projectRoot, cardId);
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["cardId"] = result.CardId,
            ["path"] = result.Path,
            ["absolutePath"] = result.AbsolutePath,
            ["revision"] = result.Revision,
            ["markdown"] = result.Markdown
        };
    }

    private async Task<JsonObject> ListOpenProjectsAsync()
    {
        var projects = await _catalog.ListOpenProjectsAsync();
        return new JsonObject
        {
            ["catalogPath"] = _catalog.CatalogPath,
            ["count"] = projects.Count,
            ["projects"] = JsonSerializer.SerializeToNode(projects, _json)
        };
    }

    private static JsonObject FindProject(JsonObject arguments)
    {
        var path = RequiredString(arguments, "path");
        var projectRoot = DodaluProjectLocator.FindProjectRoot(path);
        return new JsonObject
        {
            ["path"] = Path.GetFullPath(path),
            ["found"] = projectRoot is not null,
            ["projectRoot"] = projectRoot
        };
    }

    private async Task EnsureMcpEffortWritesAllowedAsync(string projectRoot)
    {
        var board = await _mediator.Send(new GetBoardRequest(projectRoot));
        if (!board.Board.Features.AllowsMcpEffortWrites)
        {
            throw new InvalidOperationException(
                "MCP effort writes are disabled for this board (allowMcpEffortWrites). Turn the setting on in Dodalu board Features if the user explicitly wants agents to log effort.");
        }
    }

    private async Task<JsonObject> GetCardEffortAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var cardId = RequiredString(arguments, "cardId");
        var result = await _mediator.Send(new GetCardEffortRequest(projectRoot, cardId));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["snapshot"] = JsonSerializer.SerializeToNode(result.Snapshot, _json),
            ["entries"] = JsonSerializer.SerializeToNode(result.Entries, _json)
        };
    }

    private async Task<JsonObject> SetCardInitialEstimateAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        await EnsureMcpEffortWritesAllowedAsync(projectRoot);
        var cardId = RequiredString(arguments, "cardId");
        decimal? estimate = null;
        if (arguments.ContainsKey("initialEstimate") && arguments["initialEstimate"] is not null)
        {
            estimate = arguments["initialEstimate"]!.GetValue<decimal>();
        }

        var result = await _mediator.Send(new SetCardInitialEstimateRequest(projectRoot, cardId, estimate));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["updated"] = result.Updated,
            ["snapshot"] = JsonSerializer.SerializeToNode(result.Snapshot, _json)
        };
    }

    private async Task<JsonObject> AddWorkEntryAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        await EnsureMcpEffortWritesAllowedAsync(projectRoot);
        var cardId = RequiredString(arguments, "cardId");
        var date = RequiredString(arguments, "date");
        var time = arguments["time"]?.GetValue<string>();
        var spent = arguments["spent"]?.GetValue<decimal>()
            ?? throw new InvalidOperationException("spent is required.");
        var remaining = arguments["remaining"]?.GetValue<decimal>()
            ?? throw new InvalidOperationException("remaining is required.");
        var result = await _mediator.Send(new AddWorkEntryRequest(
            projectRoot,
            cardId,
            date,
            time,
            spent,
            remaining));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["created"] = result.Created,
            ["entry"] = JsonSerializer.SerializeToNode(result.Entry, _json),
            ["snapshot"] = JsonSerializer.SerializeToNode(result.Snapshot, _json)
        };
    }

    private async Task<JsonObject> UpdateWorkEntryAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        await EnsureMcpEffortWritesAllowedAsync(projectRoot);
        var cardId = RequiredString(arguments, "cardId");
        var entryId = RequiredString(arguments, "entryId");
        string? date = arguments["date"]?.GetValue<string>();
        string? time = arguments.ContainsKey("time") ? arguments["time"]?.GetValue<string>() : null;
        var clearTime = arguments["clearTime"]?.GetValue<bool>() == true;
        decimal? spent = arguments.ContainsKey("spent") && arguments["spent"] is not null
            ? arguments["spent"]!.GetValue<decimal>()
            : null;
        decimal? remaining = arguments.ContainsKey("remaining") && arguments["remaining"] is not null
            ? arguments["remaining"]!.GetValue<decimal>()
            : null;
        var result = await _mediator.Send(new UpdateWorkEntryRequest(
            projectRoot,
            cardId,
            entryId,
            date,
            time,
            clearTime,
            spent,
            remaining));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["updated"] = result.Updated,
            ["entry"] = JsonSerializer.SerializeToNode(result.Entry, _json),
            ["snapshot"] = JsonSerializer.SerializeToNode(result.Snapshot, _json)
        };
    }

    private async Task<JsonObject> DeleteWorkEntryAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        await EnsureMcpEffortWritesAllowedAsync(projectRoot);
        var cardId = RequiredString(arguments, "cardId");
        var entryId = RequiredString(arguments, "entryId");
        var result = await _mediator.Send(new DeleteWorkEntryRequest(projectRoot, cardId, entryId));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["deleted"] = result.Deleted,
            ["snapshot"] = JsonSerializer.SerializeToNode(result.Snapshot, _json)
        };
    }

    private async Task<JsonObject> ListCardAttachmentsAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var cardId = RequiredString(arguments, "cardId");
        var result = await _mediator.Send(new ListCardAttachmentsRequest(projectRoot, cardId));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["cardId"] = result.CardId,
            ["count"] = result.Count,
            ["attachments"] = JsonSerializer.SerializeToNode(result.Attachments, _json)
        };
    }

    private async Task<JsonObject> AddCardAttachmentAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var cardId = RequiredString(arguments, "cardId");
        var path = RequiredString(arguments, "path");
        var result = await _mediator.Send(new LinkCardAttachmentRequest(projectRoot, cardId, path));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["linked"] = result.Linked,
            ["alreadyLinked"] = result.AlreadyLinked,
            ["attachment"] = result.Attachment is null
                ? null
                : JsonSerializer.SerializeToNode(result.Attachment, _json),
            ["card"] = JsonSerializer.SerializeToNode(result.Card, _json)
        };
    }

    private async Task<JsonObject> RemoveCardAttachmentAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var cardId = RequiredString(arguments, "cardId");
        var path = RequiredString(arguments, "path");
        var result = await _mediator.Send(new UnlinkCardAttachmentRequest(projectRoot, cardId, path));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["removed"] = result.Removed,
            ["card"] = JsonSerializer.SerializeToNode(result.Card, _json)
        };
    }

    private async Task<JsonObject> ListCardNotesAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var cardId = RequiredString(arguments, "cardId");
        var result = await _mediator.Send(new ListCardNotesRequest(projectRoot, cardId));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["cardId"] = result.CardId,
            ["count"] = result.Count,
            ["notes"] = JsonSerializer.SerializeToNode(result.Notes, _json)
        };
    }

    private async Task<JsonObject> AddCardNoteAsync(JsonObject arguments)
    {
        var projectRoot = RequireProjectRoot(arguments);
        var cardId = RequiredString(arguments, "cardId");
        var text = RequiredString(arguments, "text");
        var result = await _mediator.Send(new AddCardNoteRequest(projectRoot, cardId, text));
        return new JsonObject
        {
            ["projectRoot"] = projectRoot,
            ["created"] = result.Created,
            ["note"] = JsonSerializer.SerializeToNode(result.Note, _json),
            ["notes"] = JsonSerializer.SerializeToNode(result.Notes, _json)
        };
    }

    private static string RequireProjectRoot(JsonObject arguments)
    {
        var projectRoot = arguments["projectRoot"]?.GetValue<string>();
        SnapFileAccessPolicy.Current.EnsureAllowed(projectRoot);
        return DodaluProjectLocator.RequireExistingDodaluProject(projectRoot);
    }

    private static BoardCardInput ParseCardInput(JsonObject arguments)
    {
        var parent = ParseOptionalParent(arguments);
        var stage = arguments["stage"]?.GetValue<string>();
        if (parent is not null && !string.IsNullOrWhiteSpace(stage))
        {
            throw new InvalidOperationException(
                "create/update card accepts stage or parent, not both.");
        }

        return new BoardCardInput
        {
            Id = arguments["id"]?.GetValue<string>(),
            Title = arguments["title"]?.GetValue<string>(),
            Stage = stage,
            Kind = arguments["kind"]?.GetValue<string>(),
            Parent = parent,
            Order = arguments["order"]?.GetValue<int>(),
            Summary = arguments["summary"]?.GetValue<string>(),
            Tags = ParseStringArray(arguments, "tags"),
            AddTags = ParseStringArray(arguments, "addTags"),
            RemoveTags = ParseStringArray(arguments, "removeTags"),
            BackingDoc = arguments["backingDoc"]?.GetValue<string>()
        };
    }

    private static CardParent? ParseOptionalParent(JsonObject arguments)
    {
        if (arguments["parent"] is not JsonObject node)
        {
            return null;
        }

        var type = node["type"]?.GetValue<string>()?.Trim();
        var id = node["id"]?.GetValue<string>()?.Trim();
        if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidOperationException(
                "parent requires type ('stage' or 'bucket') and id.");
        }

        if (string.Equals(type, CardParentTypes.Stage, StringComparison.OrdinalIgnoreCase))
        {
            return CardParent.ForStage(id);
        }

        if (string.Equals(type, CardParentTypes.Bucket, StringComparison.OrdinalIgnoreCase))
        {
            return CardParent.ForBucket(id);
        }

        throw new InvalidOperationException("parent.type must be 'stage' or 'bucket'.");
    }

    private static string? ResolveBeforeCardIdForPlacement(
        GetBoardResult board,
        CardParent parent,
        string movingCardId,
        MoveCardStagePlacement placement,
        int? order)
    {
        if (order is > 0)
        {
            var sibling = board.Board.Cards
                .Where(card =>
                    !card.IsArchived
                    && card.Parent?.EqualsParent(parent) == true
                    && !string.Equals(card.Id, movingCardId, StringComparison.OrdinalIgnoreCase)
                    && card.Index >= order.Value)
                .OrderBy(card => card.Index)
                .ThenBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            return sibling?.Id;
        }

        if (placement != MoveCardStagePlacement.Prepend)
        {
            return null;
        }

        return board.Board.Cards
            .Where(card =>
                !card.IsArchived
                && card.Parent?.EqualsParent(parent) == true
                && !string.Equals(card.Id, movingCardId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(card => card.Index)
            .ThenBy(card => card.Id, StringComparer.OrdinalIgnoreCase)
            .Select(card => card.Id)
            .FirstOrDefault();
    }

    private static List<string>? ParseStringArray(JsonObject arguments, string name)
    {
        if (arguments[name] is not JsonArray array)
        {
            return null;
        }

        return array
            .Select(node => node?.GetValue<string>())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToList();
    }

    private static MoveCardStagePlacement ParsePlacement(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return MoveCardStagePlacement.Append;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "prepend" => MoveCardStagePlacement.Prepend,
            "preserve" => MoveCardStagePlacement.Preserve,
            "append" => MoveCardStagePlacement.Append,
            _ => throw new InvalidOperationException(
                "placement must be one of: append, prepend, preserve.")
        };
    }

    private static BucketChildDisposition ParseBucketDisposition(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                "disposition is required (move, archive, or delete).");
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "move" => BucketChildDisposition.MoveToStage,
            "archive" => BucketChildDisposition.Archive,
            "delete" => BucketChildDisposition.Delete,
            _ => throw new InvalidOperationException(
                "disposition must be one of: move, archive, delete.")
        };
    }

    private static string RequiredString(JsonObject arguments, string name)
    {
        var value = arguments[name]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{name} is required.");
        }

        return value;
    }
}
