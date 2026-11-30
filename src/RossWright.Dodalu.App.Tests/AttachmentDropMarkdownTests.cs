using Avalonia.Input;
using RossWright.Dodalu.App.Services;
using Xunit;

namespace RossWright.Dodalu.App.Tests;

public sealed class AttachmentDropMarkdownTests
{
    [Fact]
    public void TryBuildFromDataTransfer_builds_image_markdown_for_attachment_payload()
    {
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(
            CardAttachmentDrag.Payload("docs/dodalu/cards/00098/paste.png")));

        var markdown = AttachmentDropMarkdown.TryBuildFromDataTransfer(
            transfer,
            "/tmp/project");

        Assert.Equal(
            "![paste](docs/dodalu/cards/00098/paste.png)",
            markdown);
    }

    [Fact]
    public void CanAcceptDataTransfer_accepts_internal_attachment_payload()
    {
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(
            CardAttachmentDrag.Payload("docs/dodalu/cards/00098/paste.png")));

        Assert.True(AttachmentDropMarkdown.CanAcceptDataTransfer(transfer, "/tmp/project"));
    }

    [Fact]
    public void CanAcceptDataTransfer_accepts_external_file_path()
    {
        var file = Path.Combine(Path.GetTempPath(), $"dodalu-drop-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(file, [0x89, 0x50, 0x4E, 0x47]);

        try
        {
            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.CreateText(file));

            Assert.True(AttachmentDropMarkdown.CanAcceptDataTransfer(transfer, "/tmp/project"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
