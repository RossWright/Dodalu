using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using RossWright.MetalChain;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Mcp.Tests;

public sealed class McpJsonRpcIntegrationTests
{
    [Fact]
    public async Task ToolsList_IncludesExpectedBoardTools()
    {
        var responses = await RunServerAsync(
            catalogPath: CreateTempCatalogPath(),
            requests: [ToolsListRequest()]);

        var tools = responses.Single()["result"]!["tools"]!.AsArray()
            .Select(node => node!["name"]!.GetValue<string>())
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("dodalu_get_board", tools);
        Assert.Contains("dodalu_list_cards", tools);
        Assert.Contains("dodalu_list_tags", tools);
        Assert.Contains("dodalu_create_card", tools);
        Assert.Contains("dodalu_update_card", tools);
        Assert.Contains("dodalu_move_card", tools);
        Assert.Contains("dodalu_put_cards_in_bucket", tools);
        Assert.Contains("dodalu_delete_bucket", tools);
        Assert.Contains("dodalu_validate_board", tools);
        Assert.Contains("dodalu_ensure_card_document", tools);
        Assert.Contains("dodalu_list_open_projects", tools);
        Assert.Contains("dodalu_find_project", tools);
        Assert.Contains("dodalu_get_card_effort", tools);
        Assert.Contains("dodalu_add_work_entry", tools);
        Assert.Contains("dodalu_set_card_initial_estimate", tools);
        Assert.Contains("dodalu_update_work_entry", tools);
        Assert.Contains("dodalu_delete_work_entry", tools);
        Assert.Contains("dodalu_list_card_attachments", tools);
        Assert.Contains("dodalu_add_card_attachment", tools);
        Assert.Contains("dodalu_remove_card_attachment", tools);
        Assert.Contains("dodalu_list_card_notes", tools);
        Assert.Contains("dodalu_add_card_note", tools);
        Assert.DoesNotContain("dodalu_get_inbox", tools);
        Assert.DoesNotContain("dodalu_send_message", tools);
    }

    [Fact]
    public async Task CreateAndUpdateCard_Tags_CreatesCatalogEntries()
    {
        var projectRoot = CreateTempProjectRoot();
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Tagged",
                            ["tags"] = new JsonArray("Bug")
                        }),
                    ToolCallRequest(
                        2,
                        "dodalu_update_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["id"] = "00001",
                            ["addTags"] = new JsonArray("Docs"),
                            ["removeTags"] = new JsonArray("bug")
                        }),
                    ToolCallRequest(
                        3,
                        "dodalu_list_tags",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot
                        })
                ]);

            Assert.Equal(3, responses.Count);
            var listTags = ToolPayload(responses[2]);
            Assert.Equal(2, listTags["count"]!.GetValue<int>());

            var board = await new DodaluBoardStore().LoadStateAsync(projectRoot);
            Assert.Equal(["docs"], board.Cards.Single(card => card.Id == "00001").Tags);
            Assert.Contains(board.Tags, tag => tag.Id == "bug");
            Assert.Contains(board.Tags, tag => tag.Id == "docs");
        }
        finally
        {
            DeleteTempPath(projectRoot);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task CardAttachments_Link_List_And_Unlink()
    {
        var projectRoot = CreateTempProjectRoot();
        var catalogPath = CreateTempCatalogPath();
        var file = Path.Combine(projectRoot, "docs", "diagram.png");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, [0x89, 0x50, 0x4E, 0x47]);

        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Attach me"
                        }),
                    ToolCallRequest(
                        2,
                        "dodalu_add_card_attachment",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["cardId"] = "00001",
                            ["path"] = "docs/diagram.png"
                        }),
                    ToolCallRequest(
                        3,
                        "dodalu_list_card_attachments",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["cardId"] = "00001"
                        }),
                    ToolCallRequest(
                        4,
                        "dodalu_remove_card_attachment",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["cardId"] = "00001",
                            ["path"] = "docs/diagram.png"
                        })
                ]);

            var linked = ToolPayload(responses[1]);
            Assert.True(linked["linked"]!.GetValue<bool>());
            Assert.Equal("docs/diagram.png", linked["attachment"]!["path"]!.GetValue<string>());

            var listed = ToolPayload(responses[2]);
            Assert.Equal(1, listed["count"]!.GetValue<int>());
            Assert.True(listed["attachments"]![0]!["existsOnDisk"]!.GetValue<bool>());

            var removed = ToolPayload(responses[3]);
            Assert.True(removed["removed"]!.GetValue<bool>());

            var board = await new DodaluBoardStore().LoadStateAsync(projectRoot);
            Assert.Null(board.Cards[0].Attachments);
            Assert.True(File.Exists(file));
        }
        finally
        {
            DeleteTempPath(projectRoot);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task CardNotes_Add_And_List_Leave_Summary_Unchanged()
    {
        var projectRoot = CreateTempProjectRoot();
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Noted",
                            ["summary"] = "Original summary"
                        }),
                    ToolCallRequest(
                        2,
                        "dodalu_add_card_note",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["cardId"] = "00001",
                            ["text"] = "Agent update"
                        }),
                    ToolCallRequest(
                        3,
                        "dodalu_list_card_notes",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["cardId"] = "00001"
                        })
                ]);

            var added = ToolPayload(responses[1]);
            Assert.True(added["created"]!.GetValue<bool>());
            Assert.Equal("Agent update", added["note"]!["text"]!.GetValue<string>());

            var listed = ToolPayload(responses[2]);
            Assert.Equal(1, listed["count"]!.GetValue<int>());
            Assert.Equal("Agent update", listed["notes"]![0]!["text"]!.GetValue<string>());

            var board = await new DodaluBoardStore().LoadStateAsync(projectRoot);
            Assert.Equal("Original summary", board.Cards.Single(card => card.Id == "00001").Summary);
            Assert.True(File.Exists(Path.Combine(projectRoot, "docs", "dodalu", "cards", "00001.notes.json")));
        }
        finally
        {
            DeleteTempPath(projectRoot);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task Bucket_Create_ListContained_Move_PutIn_And_Delete()
    {
        var projectRoot = CreateTempProjectRoot();
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Empty bucket",
                            ["kind"] = "bucket",
                            ["stage"] = "to-do"
                        }),
                    ToolCallRequest(
                        2,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Child",
                            ["parent"] = new JsonObject
                            {
                                ["type"] = "bucket",
                                ["id"] = "00001"
                            }
                        }),
                    ToolCallRequest(
                        3,
                        "dodalu_list_cards",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["stage"] = "to-do"
                        }),
                    ToolCallRequest(
                        4,
                        "dodalu_list_cards",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["parent"] = new JsonObject
                            {
                                ["type"] = "bucket",
                                ["id"] = "00001"
                            }
                        }),
                    ToolCallRequest(
                        5,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Loose A",
                            ["stage"] = "doing"
                        }),
                    ToolCallRequest(
                        6,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Loose B",
                            ["stage"] = "doing"
                        }),
                    ToolCallRequest(
                        7,
                        "dodalu_put_cards_in_bucket",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Grouped",
                            ["cardIds"] = new JsonArray("00003", "00004")
                        }),
                    ToolCallRequest(
                        8,
                        "dodalu_move_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["id"] = "00002",
                            ["parent"] = new JsonObject
                            {
                                ["type"] = "bucket",
                                ["id"] = "00005"
                            }
                        }),
                    ToolCallRequest(
                        9,
                        "dodalu_delete_bucket",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["id"] = "00001",
                            ["disposition"] = "delete"
                        }),
                    ToolCallRequest(
                        10,
                        "dodalu_delete_bucket",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["id"] = "00005",
                            ["disposition"] = "move",
                            ["targetStage"] = "done"
                        })
                ]);

            Assert.Equal(10, responses.Count);
            Assert.True(ToolPayload(responses[0])["created"]!.GetValue<bool>());
            Assert.Equal("bucket", ToolPayload(responses[0])["card"]!["kind"]!.GetValue<string>());

            var stageList = ToolPayload(responses[2]);
            Assert.Equal(1, stageList["count"]!.GetValue<int>());
            Assert.Equal("00001", stageList["cards"]![0]!["id"]!.GetValue<string>());

            var contained = ToolPayload(responses[3]);
            Assert.Equal(1, contained["count"]!.GetValue<int>());
            Assert.Equal("00002", contained["cards"]![0]!["id"]!.GetValue<string>());

            Assert.True(ToolPayload(responses[6])["created"]!.GetValue<bool>());
            Assert.Equal(2, ToolPayload(responses[6])["childIds"]!.AsArray().Count);
            Assert.True(ToolPayload(responses[7])["moved"]!.GetValue<bool>());
            Assert.True(ToolPayload(responses[8])["deleted"]!.GetValue<bool>());
            Assert.True(ToolPayload(responses[9])["deleted"]!.GetValue<bool>());

            var board = await new DodaluBoardStore().LoadStateAsync(projectRoot);
            Assert.DoesNotContain(board.Cards, card => card.Id is "00001" or "00005");
            Assert.Equal("done", board.Cards.Single(card => card.Id == "00003").StageId);
            Assert.Equal("done", board.Cards.Single(card => card.Id == "00004").StageId);
            Assert.Equal("done", board.Cards.Single(card => card.Id == "00002").StageId);
        }
        finally
        {
            DeleteTempPath(projectRoot);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task CreateCard_WithProjectRoot_Works()
    {
        var projectRoot = CreateTempProjectRoot();
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "MCP card",
                            ["summary"] = "Created via MCP"
                        })
                ]);

            var payload = ToolPayload(responses.Single());
            Assert.True(payload["created"]!.GetValue<bool>());
            Assert.Equal("00001", payload["card"]!["id"]!.GetValue<string>());

            var board = await new DodaluBoardStore().LoadStateAsync(projectRoot);
            Assert.Contains(board.Cards, card => card.Id == "00001");
            Assert.Equal(2, board.NextCardNumber);
        }
        finally
        {
            DeleteTempPath(projectRoot);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task CreateCard_MissingProjectRoot_Fails()
    {
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["title"] = "Missing root"
                        })
                ]);

            var response = responses.Single();
            Assert.Null(response["result"]);
            Assert.Contains("projectRoot", response["error"]!["message"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task TwoDifferentProjectRoots_WorkInSameServerProcess()
    {
        var projectA = CreateTempProjectRoot();
        var projectB = CreateTempProjectRoot();
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectA,
                            ["title"] = "Card A"
                        }),
                    ToolCallRequest(
                        2,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectB,
                            ["title"] = "Card B"
                        }),
                    ToolCallRequest(
                        3,
                        "dodalu_list_cards",
                        new JsonObject
                        {
                            ["projectRoot"] = projectA
                        }),
                    ToolCallRequest(
                        4,
                        "dodalu_list_cards",
                        new JsonObject
                        {
                            ["projectRoot"] = projectB
                        })
                ]);

            var listA = ToolPayload(responses[2]);
            var listB = ToolPayload(responses[3]);
            Assert.Equal(1, listA["count"]!.GetValue<int>());
            Assert.Equal("00001", listA["cards"]![0]!["id"]!.GetValue<string>());
            Assert.Equal(1, listB["count"]!.GetValue<int>());
            Assert.Equal("00001", listB["cards"]![0]!["id"]!.GetValue<string>());
        }
        finally
        {
            DeleteTempPath(projectA);
            DeleteTempPath(projectB);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task FindProject_And_ListOpenProjects_BasicBehavior()
    {
        var projectRoot = CreateTempProjectRoot();
        var nested = Path.Combine(projectRoot, "src", "nested");
        Directory.CreateDirectory(nested);
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var catalog = new DodaluProjectCatalog(catalogPath, TimeSpan.FromMinutes(5));
            await catalog.RegisterAsync("instance-1", projectRoot, "Demo");

            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_find_project",
                        new JsonObject
                        {
                            ["path"] = nested
                        }),
                    ToolCallRequest(
                        2,
                        "dodalu_list_open_projects",
                        new JsonObject())
                ],
                catalog);

            var found = ToolPayload(responses[0]);
            Assert.True(found["found"]!.GetValue<bool>());
            Assert.Equal(Path.GetFullPath(projectRoot), found["projectRoot"]!.GetValue<string>());

            var listed = ToolPayload(responses[1]);
            Assert.Equal(1, listed["count"]!.GetValue<int>());
            Assert.Equal(Path.GetFullPath(projectRoot), listed["projects"]![0]!["projectRoot"]!.GetValue<string>());
        }
        finally
        {
            DeleteTempPath(projectRoot);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task Initialize_And_Ping_Succeed()
    {
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = 1,
                        ["method"] = "initialize",
                        ["params"] = new JsonObject()
                    }.ToJsonString(),
                    new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = 2,
                        ["method"] = "ping"
                    }.ToJsonString()
                ]);

            Assert.Equal("2024-11-05", responses[0]["result"]!["protocolVersion"]!.GetValue<string>());
            Assert.NotNull(responses[0]["result"]!["serverInfo"]);
            Assert.NotNull(responses[1]["result"]);
            Assert.Null(responses[1]["error"]);
        }
        finally
        {
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task GetUpdateMoveValidateEnsure_HappyPath()
    {
        var projectRoot = CreateTempProjectRoot();
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(
                        1,
                        "dodalu_create_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["title"] = "Flow card",
                            ["summary"] = "start",
                            ["stage"] = "to-do"
                        }),
                    ToolCallRequest(
                        2,
                        "dodalu_get_board",
                        new JsonObject { ["projectRoot"] = projectRoot }),
                    ToolCallRequest(
                        3,
                        "dodalu_update_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["id"] = "00001",
                            ["title"] = "Flow card updated",
                            ["summary"] = "updated"
                        }),
                    ToolCallRequest(
                        4,
                        "dodalu_move_card",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["id"] = "00001",
                            ["stage"] = "doing"
                        }),
                    ToolCallRequest(
                        5,
                        "dodalu_validate_board",
                        new JsonObject { ["projectRoot"] = projectRoot }),
                    ToolCallRequest(
                        6,
                        "dodalu_ensure_card_document",
                        new JsonObject
                        {
                            ["projectRoot"] = projectRoot,
                            ["cardId"] = "00001"
                        })
                ]);

            var board = ToolPayload(responses[1]);
            Assert.Contains(
                board["board"]!["stages"]!.AsArray(),
                stage => stage!["id"]!.GetValue<string>() == "to-do");

            var updated = ToolPayload(responses[2]);
            Assert.True(updated["updated"]!.GetValue<bool>());
            Assert.Equal("Flow card updated", updated["card"]!["title"]!.GetValue<string>());

            var moved = ToolPayload(responses[3]);
            Assert.True(moved["moved"]!.GetValue<bool>());
            Assert.Equal("stage", moved["card"]!["parent"]!["type"]!.GetValue<string>());
            Assert.Equal("doing", moved["card"]!["parent"]!["id"]!.GetValue<string>());

            var validated = ToolPayload(responses[4]);
            Assert.True(validated["ok"]!.GetValue<bool>());

            var ensured = ToolPayload(responses[5]);
            Assert.False(string.IsNullOrWhiteSpace(ensured["path"]?.GetValue<string>()));
            Assert.Contains("Flow card updated", ensured["markdown"]!.GetValue<string>());
        }
        finally
        {
            DeleteTempPath(projectRoot);
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    [Fact]
    public async Task UnknownTool_ReturnsJsonRpcError()
    {
        var catalogPath = CreateTempCatalogPath();
        try
        {
            var responses = await RunServerAsync(
                catalogPath,
                [
                    ToolCallRequest(1, "dodalu_not_a_tool", new JsonObject())
                ]);

            Assert.Null(responses.Single()["result"]);
            Assert.Contains("unknown", responses.Single()["error"]!["message"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            DeleteTempPath(Path.GetDirectoryName(catalogPath)!);
        }
    }

    private static async Task<List<JsonObject>> RunServerAsync(
        string catalogPath,
        IEnumerable<string> requests,
        DodaluProjectCatalog? catalog = null)
    {
        catalog ??= new DodaluProjectCatalog(catalogPath, TimeSpan.FromMinutes(5));
        var services = new ServiceCollection()
            .AddSingleton<DodaluBoardStore>()
            .AddSingleton<DodaluWorkStore>()
            .AddSingleton<CardNotesStore>()
            .AddSingleton<CardBackingDocumentService>()
            .AddSingleton<CardAttachmentService>()
            .AddSingleton(catalog)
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
            catalog);

        var output = new StringWriter();
        var server = new McpServer(
            facade,
            new StringReader(string.Join(Environment.NewLine, requests) + Environment.NewLine),
            output);

        await server.RunAsync();

        return output.ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonNode.Parse(line)!.AsObject())
            .ToList();
    }

    private static string ToolsListRequest()
    {
        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/list"
        }.ToJsonString();
    }

    private static string ToolCallRequest(int id, string name, JsonObject arguments)
    {
        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = "tools/call",
            ["params"] = new JsonObject
            {
                ["name"] = name,
                ["arguments"] = arguments
            }
        }.ToJsonString();
    }

    private static JsonObject ToolPayload(JsonObject response)
    {
        var content = response["result"]!["content"]!.AsArray();
        return JsonNode.Parse(content.Single()!["text"]!.GetValue<string>())!.AsObject();
    }

    private static string CreateTempProjectRoot()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "dodalu-mcp-json-rpc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        new DodaluBoardStore().LoadStateAsync(projectRoot).GetAwaiter().GetResult();
        return projectRoot;
    }

    private static string CreateTempCatalogPath()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dodalu-mcp-catalog-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "project-catalog.json");
    }

    private static void DeleteTempPath(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
