using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using RossWright.MetalChain;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;

var services = new ServiceCollection()
    .AddSingleton<DodaluBoardStore>()
    .AddSingleton<DodaluWorkStore>()
    .AddSingleton<CardNotesStore>()
    .AddSingleton<CardBackingDocumentService>()
    .AddSingleton<CardAttachmentService>()
    .AddSingleton<DodaluProjectCatalog>()
    .AddMetalChain();
services.AddMetalChainHandlers(typeof(MoveCardStageHandler));
services.AddMetalChainHandlers(typeof(GetBoardHandler));
services.AddMetalChainHandlers(typeof(ListCardsHandler));
services.AddMetalChainHandlers(typeof(CreateCardHandler));
services.AddMetalChainHandlers(typeof(UpdateCardHandler));
services.AddMetalChainHandlers(typeof(ValidateBoardHandler));
services.AddMetalChainHandlers(typeof(PutCardsInBucketHandler));
services.AddMetalChainHandlers(typeof(MoveCardsToParentHandler));
services.AddMetalChainHandlers(typeof(DeleteBucketHandler));
services.AddMetalChainHandlers(typeof(GetCardEffortHandler));
services.AddMetalChainHandlers(typeof(SetCardInitialEstimateHandler));
services.AddMetalChainHandlers(typeof(AddWorkEntryHandler));
services.AddMetalChainHandlers(typeof(UpdateWorkEntryHandler));
services.AddMetalChainHandlers(typeof(DeleteWorkEntryHandler));
services.AddMetalChainHandlers(typeof(ListCardAttachmentsHandler));
services.AddMetalChainHandlers(typeof(LinkCardAttachmentHandler));
services.AddMetalChainHandlers(typeof(UnlinkCardAttachmentHandler));
services.AddMetalChainHandlers(typeof(ListCardNotesHandler));
services.AddMetalChainHandlers(typeof(AddCardNoteHandler));
using var provider = services.BuildServiceProvider(new ServiceProviderOptions
{
    ValidateOnBuild = true,
    ValidateScopes = true
});

var facade = new DodaluBoardMcpFacade(
    provider.GetRequiredService<IMediator>(),
    provider.GetRequiredService<CardBackingDocumentService>(),
    provider.GetRequiredService<DodaluProjectCatalog>());
var server = new McpServer(facade);
await server.RunAsync();

public sealed class McpServer
{
    private readonly DodaluBoardMcpFacade _facade;
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly JsonSerializerOptions _json = DodaluJsonOptions.Create(indented: false);

    public McpServer(DodaluBoardMcpFacade facade)
        : this(facade, Console.In, Console.Out)
    {
    }

    public McpServer(DodaluBoardMcpFacade facade, TextReader input, TextWriter output)
    {
        _facade = facade;
        _input = input;
        _output = output;
    }

    public async Task RunAsync()
    {
        string? line;
        while ((line = await _input.ReadLineAsync()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonObject? request = null;
            JsonNode? id = null;
            try
            {
                request = JsonNode.Parse(line)?.AsObject();
                if (request is null)
                {
                    continue;
                }

                id = request["id"]?.DeepClone();
                var method = request["method"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(method))
                {
                    if (id is not null)
                    {
                        await WriteErrorAsync(id, -32600, "Missing method.");
                    }

                    continue;
                }

                if (id is null)
                {
                    continue;
                }

                var result = await HandleRequestAsync(method, request["params"]);
                await WriteResponseAsync(id, result);
            }
            catch (Exception ex)
            {
                if (id is not null)
                {
                    await WriteErrorAsync(id, -32000, ex.Message);
                }
            }
        }
    }

    private async Task<JsonNode?> HandleRequestAsync(string method, JsonNode? parameters)
    {
        return method switch
        {
            "initialize" => InitializeResult(),
            "tools/list" => ToolsListResult(),
            "tools/call" => await CallToolAsync(parameters),
            "ping" => new JsonObject(),
            _ => throw new InvalidOperationException($"Unsupported method '{method}'.")
        };
    }

    private static JsonObject InitializeResult()
    {
        return new JsonObject
        {
            ["protocolVersion"] = "2024-11-05",
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject()
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = "dodalu",
                ["version"] = VersionInfo.Version
            }
        };
    }

    internal static JsonObject ToolsListResult()
    {
        return new JsonObject
        {
            ["tools"] = new JsonArray
            {
                Tool(
                    "dodalu_get_board",
                    "Read the full Dodalu Board JSON for a project.",
                    ProjectRootSchema()),
                Tool(
                    "dodalu_list_cards",
                    "List cards for a project. Optional stage (top-level cards/buckets in that stage), parent ({type,id}), or includeContained with stage to also list cards inside buckets. Each card includes tags (tag ids) and parent.",
                    ProjectRootSchema(
                        ("stage", new JsonObject { ["type"] = "string" }),
                        ("parent", ParentSchema()),
                        ("includeContained", new JsonObject
                        {
                            ["type"] = "boolean",
                            ["description"] = "When filtering by stage, also include cards whose parent is a bucket in that stage."
                        }))),
                Tool(
                    "dodalu_list_tags",
                    "List project tags (id, title, color) from the board catalog.",
                    ProjectRootSchema()),
                Tool(
                    "dodalu_create_card",
                    "Create one card or bucket. Id is assigned by Dodalu as a 5-digit number (00001). Use kind=bucket for an empty bucket (parent must be a stage). Use parent={type:bucket,id} to create a card inside a bucket. Pass stage or parent, never both. tags may be tag ids or titles; unknown titles create tags with a unique color.",
                    CardInputSchema(requireTitle: true)),
                Tool(
                    "dodalu_update_card",
                    "Update fields on one existing card or bucket. Omitted fields are preserved. Use tags to replace, or addTags/removeTags to adjust. Reparent with dodalu_move_card (not parent here). Tag values may be ids or titles; unknown titles in tags/addTags create tags with a unique color.",
                    CardInputSchema(requireTitle: false)),
                Tool(
                    "dodalu_move_card",
                    "Move one card or bucket. Pass stage (top-level) or parent={type,id} (stage or bucket), never both. Buckets cannot move into buckets. Optional order/placement.",
                    ProjectRootSchema(
                        ("id", new JsonObject { ["type"] = "string" }),
                        ("stage", new JsonObject { ["type"] = "string" }),
                        ("parent", ParentSchema()),
                        ("order", new JsonObject { ["type"] = "integer" }),
                        ("placement", new JsonObject
                        {
                            ["type"] = "string",
                            ["enum"] = new JsonArray("append", "prepend", "preserve")
                        }),
                        requiredExtra: ["id"])),
                Tool(
                    "dodalu_put_cards_in_bucket",
                    "Create a bucket from existing cards (Put In Bucket). Selected cards may be in any stages; they must not include buckets. The new bucket is placed at the first card's stage/index.",
                    ProjectRootSchema(
                        ("title", new JsonObject { ["type"] = "string" }),
                        ("cardIds", new JsonObject
                        {
                            ["type"] = "array",
                            ["items"] = new JsonObject { ["type"] = "string" },
                            ["description"] = "Card ids to place in the new bucket"
                        }),
                        ("tags", new JsonObject
                        {
                            ["type"] = "array",
                            ["items"] = new JsonObject { ["type"] = "string" },
                            ["description"] = "Tag ids or titles for the new bucket"
                        }),
                        requiredExtra: ["title", "cardIds"])),
                Tool(
                    "dodalu_delete_bucket",
                    "Delete a bucket. disposition=move requires targetStage (children become top-level there); archive or delete applies to the bucket and its children.",
                    ProjectRootSchema(
                        ("id", new JsonObject { ["type"] = "string" }),
                        ("disposition", new JsonObject
                        {
                            ["type"] = "string",
                            ["enum"] = new JsonArray("move", "archive", "delete")
                        }),
                        ("targetStage", new JsonObject
                        {
                            ["type"] = "string",
                            ["description"] = "Required when disposition is move"
                        }),
                        requiredExtra: ["id", "disposition"])),
                Tool(
                    "dodalu_validate_board",
                    "Validate the Dodalu Board and return findings.",
                    ProjectRootSchema()),
                Tool(
                    "dodalu_ensure_card_document",
                    "Ensure a card backing Markdown document exists and return its contents.",
                    ProjectRootSchema(
                        ("cardId", new JsonObject { ["type"] = "string" }),
                        requiredExtra: ["cardId"])),
                Tool(
                    "dodalu_list_open_projects",
                    "List Dodalu projects currently registered as open by desktop app instances.",
                    new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject(),
                        ["additionalProperties"] = false
                    }),
                Tool(
                    "dodalu_find_project",
                    "Walk up from a path to find a folder that contains a Dodalu board (dodalu.json).",
                    new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["path"] = new JsonObject { ["type"] = "string" }
                        },
                        ["required"] = new JsonArray("path"),
                        ["additionalProperties"] = false
                    }),
                Tool(
                    "dodalu_get_card_effort",
                    "Read a card's effort snapshot and work entries from dodalu.work.json. Does not require allowMcpEffortWrites.",
                    ProjectRootSchema(
                        ("cardId", new JsonObject { ["type"] = "string" }),
                        requiredExtra: ["cardId"])),
                Tool(
                    "dodalu_set_card_initial_estimate",
                    "Set or clear a card's initial effort estimate. Locked after work exists. Requires allowMcpEffortWrites. Do not invent estimates unless the user explicitly asks.",
                    ProjectRootSchema(
                        [
                            ("cardId", new JsonObject { ["type"] = "string" }),
                            ("initialEstimate", new JsonObject
                            {
                                ["type"] = "number",
                                ["description"] = "Non-negative effort; omit or null to clear when no work entries exist."
                            })
                        ],
                        requiredExtra: ["cardId"])),
                Tool(
                    "dodalu_add_work_entry",
                    "Append a work entry (date, optional time, spent, remaining). Requires allowMcpEffortWrites. Do not log work unless the user explicitly asks.",
                    ProjectRootSchema(
                        ("cardId", new JsonObject { ["type"] = "string" }),
                        ("date", new JsonObject { ["type"] = "string", ["description"] = "YYYY-MM-DD" }),
                        ("time", new JsonObject { ["type"] = "string", ["description"] = "HH:mm or omit/null" }),
                        ("spent", new JsonObject { ["type"] = "number" }),
                        ("remaining", new JsonObject { ["type"] = "number" }),
                        requiredExtra: ["cardId", "date", "spent", "remaining"])),
                Tool(
                    "dodalu_update_work_entry",
                    "Update one work entry. Requires allowMcpEffortWrites. clearTime=true clears time while preserving date.",
                    ProjectRootSchema(
                        [
                            ("cardId", new JsonObject { ["type"] = "string" }),
                            ("entryId", new JsonObject { ["type"] = "string" }),
                            ("date", new JsonObject { ["type"] = "string" }),
                            ("time", new JsonObject { ["type"] = "string" }),
                            ("clearTime", new JsonObject { ["type"] = "boolean" }),
                            ("spent", new JsonObject { ["type"] = "number" }),
                            ("remaining", new JsonObject { ["type"] = "number" })
                        ],
                        requiredExtra: ["cardId", "entryId"])),
                Tool(
                    "dodalu_delete_work_entry",
                    "Delete one work entry. Requires allowMcpEffortWrites.",
                    ProjectRootSchema(
                        [
                            ("cardId", new JsonObject { ["type"] = "string" }),
                            ("entryId", new JsonObject { ["type"] = "string" })
                        ],
                        requiredExtra: ["cardId", "entryId"])),
                Tool(
                    "dodalu_list_card_attachments",
                    "List attachment links on a card (path, source, showOnFace, existsOnDisk). Buckets cannot have attachments.",
                    ProjectRootSchema(
                        ("cardId", new JsonObject { ["type"] = "string" }),
                        requiredExtra: ["cardId"])),
                Tool(
                    "dodalu_add_card_attachment",
                    "Link an existing project file or folder on a card's attachment manifest. Does not copy bytes or delete files. Path must exist under projectRoot (project-relative or absolute).",
                    ProjectRootSchema(
                        [
                            ("cardId", new JsonObject { ["type"] = "string" }),
                            ("path", new JsonObject
                            {
                                ["type"] = "string",
                                ["description"] = "Project-relative or absolute path to an existing file/folder"
                            })
                        ],
                        requiredExtra: ["cardId", "path"])),
                Tool(
                    "dodalu_remove_card_attachment",
                    "Remove an attachment link from a card without deleting files on disk. Path may be project-relative, absolute, or the stored attachment path.",
                    ProjectRootSchema(
                        [
                            ("cardId", new JsonObject { ["type"] = "string" }),
                            ("path", new JsonObject { ["type"] = "string" })
                        ],
                        requiredExtra: ["cardId", "path"])),
                Tool(
                    "dodalu_list_card_notes",
                    "List timestamped notes on a card. Notes live in sidecar files next to specs and do not change the card summary or spec Markdown.",
                    ProjectRootSchema(
                        ("cardId", new JsonObject { ["type"] = "string" }),
                        requiredExtra: ["cardId"])),
                Tool(
                    "dodalu_add_card_note",
                    "Append a timestamped note to a card. Does not change the card summary or spec Markdown. Buckets cannot have notes.",
                    ProjectRootSchema(
                        [
                            ("cardId", new JsonObject { ["type"] = "string" }),
                            ("text", new JsonObject
                            {
                                ["type"] = "string",
                                ["description"] = "Note text (1–4000 characters after trim)"
                            })
                        ],
                        requiredExtra: ["cardId", "text"]))
            }
        };
    }

    private static JsonObject Tool(string name, string description, JsonObject inputSchema)
    {
        return new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["inputSchema"] = inputSchema
        };
    }

    private static JsonObject ProjectRootSchema(
        params (string Name, JsonObject Schema)[] properties)
    {
        return ProjectRootSchema(properties, requiredExtra: null);
    }

    private static JsonObject ProjectRootSchema(
        (string Name, JsonObject Schema)[] properties,
        string[]? requiredExtra)
    {
        var props = new JsonObject
        {
            ["projectRoot"] = new JsonObject { ["type"] = "string" }
        };
        foreach (var (name, schema) in properties)
        {
            props[name] = schema;
        }

        var required = new JsonArray("projectRoot");
        if (requiredExtra is not null)
        {
            foreach (var item in requiredExtra)
            {
                required.Add(item);
            }
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = props,
            ["required"] = required,
            ["additionalProperties"] = false
        };
    }

    private static JsonObject ProjectRootSchema(
        (string Name, JsonObject Schema) property1,
        string[]? requiredExtra = null)
    {
        return ProjectRootSchema([property1], requiredExtra);
    }

    private static JsonObject ProjectRootSchema(
        (string Name, JsonObject Schema) property1,
        (string Name, JsonObject Schema) property2,
        (string Name, JsonObject Schema) property3,
        string[]? requiredExtra = null)
    {
        return ProjectRootSchema([property1, property2, property3], requiredExtra);
    }

    private static JsonObject ProjectRootSchema(
        (string Name, JsonObject Schema) property1,
        (string Name, JsonObject Schema) property2,
        (string Name, JsonObject Schema) property3,
        (string Name, JsonObject Schema) property4,
        string[]? requiredExtra = null)
    {
        return ProjectRootSchema([property1, property2, property3, property4], requiredExtra);
    }

    private static JsonObject ProjectRootSchema(
        (string Name, JsonObject Schema) property1,
        (string Name, JsonObject Schema) property2,
        (string Name, JsonObject Schema) property3,
        (string Name, JsonObject Schema) property4,
        (string Name, JsonObject Schema) property5,
        string[]? requiredExtra = null)
    {
        return ProjectRootSchema(
            [property1, property2, property3, property4, property5],
            requiredExtra);
    }

    private static JsonObject ParentSchema() => new()
    {
        ["type"] = "object",
        ["description"] = "Typed parent. Use instead of stage; never pass both.",
        ["properties"] = new JsonObject
        {
            ["type"] = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray("stage", "bucket")
            },
            ["id"] = new JsonObject { ["type"] = "string" }
        },
        ["required"] = new JsonArray("type", "id"),
        ["additionalProperties"] = false
    };

    private static JsonObject CardInputSchema(bool requireTitle)
    {
        // Create: projectRoot + title (id assigned by Dodalu). Update: projectRoot + id.
        var required = new JsonArray("projectRoot");
        if (requireTitle)
        {
            required.Add("title");
        }
        else
        {
            required.Add("id");
        }

        var tagArray = new JsonObject
        {
            ["type"] = "array",
            ["items"] = new JsonObject { ["type"] = "string" },
            ["description"] = "Tag ids or titles"
        };

        var properties = new JsonObject
        {
            ["projectRoot"] = new JsonObject { ["type"] = "string" },
            ["title"] = new JsonObject { ["type"] = "string" },
            ["stage"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Stage id. Do not pass with parent."
            },
            ["parent"] = ParentSchema(),
            ["kind"] = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray("card", "bucket"),
                ["description"] = "card (default) or bucket. Buckets parent only to stages. Omitted on update leaves kind unchanged."
            },
            ["order"] = new JsonObject { ["type"] = "integer" },
            ["summary"] = new JsonObject { ["type"] = "string" },
            ["backingDoc"] = new JsonObject { ["type"] = "string" },
            ["tags"] = tagArray,
            ["addTags"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject { ["type"] = "string" },
                ["description"] = "Tag ids or titles to add without replacing existing tags"
            },
            ["removeTags"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject { ["type"] = "string" },
                ["description"] = "Tag ids or titles to remove"
            }
        };

        if (!requireTitle)
        {
            properties["id"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Existing card id"
            };
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = required,
            ["additionalProperties"] = false
        };
    }

    private async Task<JsonObject> CallToolAsync(JsonNode? parameters)
    {
        var name = parameters?["name"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("tools/call requires params.name.");
        }

        var arguments = parameters?["arguments"]?.AsObject() ?? new JsonObject();
        var result = await _facade.InvokeToolAsync(name, arguments);
        return ToolTextResult(result.ToJsonString(_json));
    }

    private static JsonObject ToolTextResult(string text)
    {
        return new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = text
                }
            }
        };
    }

    private async Task WriteResponseAsync(JsonNode id, JsonNode? result)
    {
        var response = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id.DeepClone(),
            ["result"] = result
        };
        await _output.WriteLineAsync(response.ToJsonString(_json));
        await _output.FlushAsync();
    }

    private async Task WriteErrorAsync(JsonNode id, int code, string message)
    {
        var response = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id.DeepClone(),
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message
            }
        };
        await _output.WriteLineAsync(response.ToJsonString(_json));
        await _output.FlushAsync();
    }
}

internal static class VersionInfo
{
    public static string Version
    {
        get
        {
            var assembly = Assembly.GetExecutingAssembly();
            var informationalVersion = assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;
            return string.IsNullOrWhiteSpace(informationalVersion)
                ? assembly.GetName().Version?.ToString() ?? "unknown"
                : informationalVersion;
        }
    }
}
