using Avalonia.Media.Imaging;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Models;

public sealed class BoardTileModel
{
    public required string Path { get; init; }
    public required string Title { get; init; }
    public DateTimeOffset? LastActivityUtc { get; init; }
    public DateTimeOffset? CreatedUtc { get; init; }
    public DateTimeOffset? LastAccessUtc { get; init; }
    public DodaluState? State { get; init; }
    public Bitmap? Wallpaper { get; init; }
    public string? BackgroundColor { get; init; }
}
