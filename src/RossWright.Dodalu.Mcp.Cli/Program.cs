using Microsoft.Extensions.DependencyInjection;
using RossWright;
using RossWright.MetalChain;
using RossWright.MetalCommand;
using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Commands;

var builder = ConsoleApplication.CreateBuilder()
    .AddCommands(c => c.ScanThisAssembly());

builder.Services.AddSingleton<DodaluBoardStore>();
builder.Services.AddSingleton<DodaluWorkStore>();
builder.Services.AddSingleton<CardNotesStore>();
builder.Services.AddSingleton<CardBackingDocumentService>();
builder.Services.AddSingleton<DodaluProjectCatalog>();
builder.Services.AddMetalChain();
builder.Services.AddMetalChainHandlers(typeof(MoveCardStageHandler));
builder.Services.AddMetalChainHandlers(typeof(GetBoardHandler));
builder.Services.AddMetalChainHandlers(typeof(ListCardsHandler));
builder.Services.AddMetalChainHandlers(typeof(CreateCardHandler));
builder.Services.AddMetalChainHandlers(typeof(UpdateCardHandler));
builder.Services.AddMetalChainHandlers(typeof(ValidateBoardHandler));
builder.Services.AddMetalChainHandlers(typeof(PutCardsInBucketHandler));
builder.Services.AddMetalChainHandlers(typeof(MoveCardsToParentHandler));
builder.Services.AddMetalChainHandlers(typeof(DeleteBucketHandler));
builder.Services.AddMetalChainHandlers(typeof(GetCardEffortHandler));
builder.Services.AddMetalChainHandlers(typeof(SetCardInitialEstimateHandler));
builder.Services.AddMetalChainHandlers(typeof(AddWorkEntryHandler));
builder.Services.AddMetalChainHandlers(typeof(UpdateWorkEntryHandler));
builder.Services.AddMetalChainHandlers(typeof(DeleteWorkEntryHandler));
builder.Services.AddMetalChainHandlers(typeof(ListCardNotesHandler));
builder.Services.AddMetalChainHandlers(typeof(AddCardNoteHandler));
builder.Services.AddSingleton<DodaluBoardMcpFacade>();

builder.PromptFactory = ctx =>
    ctx.TryGetValue("project", out var p) && !string.IsNullOrWhiteSpace(p)
        ? $"dodalu:{Path.GetFileName(p)}> "
        : "dodalu> ";

await builder.Build().RunAsync(args);
