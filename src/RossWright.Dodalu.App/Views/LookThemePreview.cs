using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RossWright.Dodalu.App.Services;
using RossWright.Dodalu.Core.Models;
using IoPath = System.IO.Path;

namespace RossWright.Dodalu.App.Views;

/// <summary>
/// Mini-board look preview used by the new-board wizard and load-preset picker.
/// </summary>
internal static class LookThemePreview
{
    public static Control Build(
        DodaluLook look,
        string? templateDirectory,
        bool systemIsDark,
        BoardWallpaperService wallpapers,
        out Bitmap? ownedWallpaper)
    {
        ownedWallpaper = null;
        var appearance = look.Appearance ?? BoardAppearance.CreateDefault();
        var dark = ResolveIsDark(look.ThemeMode, systemIsDark);
        var boardBg = BoardColorPalette.BrushOrFallback(
            appearance.BackgroundColor,
            dark ? BoardAppearance.DefaultBackgroundColorDark : BoardAppearance.DefaultBackgroundColorLight);

        var root = new Panel
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        root.Children.Add(new Border
        {
            Background = boardBg,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        });

        var wallpaper = TryLoadWallpaper(appearance, templateDirectory, wallpapers);
        if (wallpaper is not null)
        {
            ownedWallpaper = wallpaper;
            var mode = WallpaperModes.Normalize(appearance.WallpaperMode);
            if (string.Equals(mode, WallpaperModes.Tile, StringComparison.OrdinalIgnoreCase))
            {
                var tiled = new TiledWallpaperControl
                {
                    Opacity = 0.55,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                tiled.SetBitmap(wallpaper);
                root.Children.Add(tiled);
            }
            else
            {
                root.Children.Add(new Image
                {
                    Source = wallpaper,
                    Opacity = 0.7,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Stretch = mode switch
                    {
                        WallpaperModes.Stretch => Stretch.Fill,
                        WallpaperModes.Zoom => Stretch.UniformToFill,
                        WallpaperModes.Center => Stretch.None,
                        _ => Stretch.Uniform
                    }
                });
            }
        }

        var stages = look.Stages.Where(s => !string.IsNullOrWhiteSpace(s.Id)).ToList();
        if (stages.Count == 0)
        {
            stages =
            [
                new StageLook { Id = "to-do", BackgroundColor = "#2b3340", Width = 1 },
                new StageLook { Id = "doing", BackgroundColor = "#314235", Width = 1 },
                new StageLook { Id = "done", BackgroundColor = "#3a3140", Width = 1 }
            ];
        }

        var opacity = BoardAppearance.NormalizeColumnOpacity(appearance.ColumnOpacity);
        var cardBg = string.IsNullOrWhiteSpace(appearance.CardBackgroundColor)
            ? (dark ? BoardAppearance.DefaultCardBackgroundDark : BoardAppearance.DefaultCardBackgroundLight)
            : appearance.CardBackgroundColor;
        var bucketBg = string.IsNullOrWhiteSpace(appearance.BucketColor)
            ? (dark ? BoardAppearance.DefaultBucketColorDark : BoardAppearance.DefaultBucketColorLight)
            : appearance.BucketColor;
        var selection = string.IsNullOrWhiteSpace(appearance.SelectionColor)
            ? BoardAppearance.DefaultSelectionColor
            : appearance.SelectionColor;
        var useSelectionFill = appearance.ChangeSelectedCardColors;

        var columns = new Grid
        {
            Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ColumnSpacing = 8
        };
        for (var i = 0; i < stages.Count; i++)
        {
            columns.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        for (var i = 0; i < stages.Count; i++)
        {
            var stage = stages[i];
            var column = BuildColumn(
                stage.BackgroundColor,
                opacity,
                cardBg,
                bucketBg,
                selection,
                useSelectionFill,
                showSelectedAndBucket: i == Math.Min(1, stages.Count - 1));
            Grid.SetColumn(column, i);
            columns.Children.Add(column);
        }

        root.Children.Add(columns);
        return root;
    }

    public static bool ResolveIsDark(string? themeMode, bool systemIsDark)
    {
        var mode = (themeMode ?? "system").Trim().ToLowerInvariant();
        return mode switch
        {
            "light" => false,
            "dark" => true,
            _ => systemIsDark
        };
    }

    private static Border BuildColumn(
        string? stageColor,
        double columnOpacity,
        string cardBg,
        string bucketBg,
        string selection,
        bool useSelectionFill,
        bool showSelectedAndBucket)
    {
        var body = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(6, 8, 6, 8)
        };
        body.Children.Add(new Border
        {
            Height = 8,
            CornerRadius = new CornerRadius(3),
            Background = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        });
        body.Children.Add(CardRect(cardBg, height: 16));
        if (showSelectedAndBucket)
        {
            if (useSelectionFill)
            {
                body.Children.Add(CardRect(selection, height: 16));
            }
            else
            {
                body.Children.Add(new Border
                {
                    Height = 16,
                    CornerRadius = new CornerRadius(3),
                    Background = BoardColorPalette.BrushOrFallback(cardBg, BoardAppearance.DefaultCardBackgroundDark),
                    BorderBrush = BoardColorPalette.BrushOrFallback(selection, BoardAppearance.DefaultSelectionColor),
                    BorderThickness = new Thickness(2),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                });
            }

            body.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = BoardColorPalette.BrushOrFallback(bucketBg, BoardAppearance.DefaultBucketColorDark),
                Padding = new Thickness(5),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        CardRect(cardBg, height: 12),
                        CardRect(cardBg, height: 12)
                    }
                }
            });
        }
        else
        {
            body.Children.Add(CardRect(cardBg, height: 16));
            body.Children.Add(CardRect(cardBg, height: 16));
        }

        return new Border
        {
            Background = BoardColorPalette.BrushOrFallback(stageColor, "#2b3340", columnOpacity),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = body
        };
    }

    private static Border CardRect(string color, double height) =>
        new()
        {
            Height = height,
            CornerRadius = new CornerRadius(3),
            Background = BoardColorPalette.BrushOrFallback(color, BoardAppearance.DefaultCardBackgroundDark),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

    private static Bitmap? TryLoadWallpaper(
        BoardAppearance appearance,
        string? templateDirectory,
        BoardWallpaperService wallpapers)
    {
        try
        {
            if (BoardWallpaperService.IsBuiltInDefault(appearance.WallpaperFile))
            {
                return BoardWallpaperService.LoadBuiltInDefaultBitmap();
            }

            var file = appearance.WallpaperFile?.Trim();
            if (string.IsNullOrWhiteSpace(file))
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(templateDirectory))
            {
                var inTemplate = IoPath.Combine(templateDirectory, IoPath.GetFileName(file));
                if (File.Exists(inTemplate))
                {
                    return new Bitmap(inTemplate);
                }

                var nested = IoPath.Combine(templateDirectory, file.Replace('/', IoPath.DirectorySeparatorChar));
                if (File.Exists(nested))
                {
                    return new Bitmap(nested);
                }
            }

            var resolved = wallpapers.ResolveWallpaperAbsolutePath("", file);
            if (resolved is not null && File.Exists(resolved))
            {
                return new Bitmap(resolved);
            }
        }
        catch
        {
            // Preview can omit wallpaper.
        }

        return null;
    }
}
