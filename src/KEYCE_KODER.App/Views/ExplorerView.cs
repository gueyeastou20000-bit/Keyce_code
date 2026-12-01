using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace KEYCE_KODER.App.Views;

public class ExplorerView : DockPanel
{
    private const string Placeholder = "__placeholder__";

    private static readonly HashSet<string> Ignored =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "bin", "obj", ".git", ".vs", "node_modules"
        };

    // Extension -> (texte de la pastille, couleur)
    private static readonly Dictionary<string, (string Label, Color Color)> FileBadges =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".cs"] = ("C#", Color.FromRgb(104, 217, 120)),
            [".js"] = ("JS", Color.FromRgb(247, 223, 30)),
            [".ts"] = ("TS", Color.FromRgb(49, 120, 198)),
            [".json"] = ("{}", Color.FromRgb(250, 204, 21)),
            [".html"] = ("<>", Color.FromRgb(251, 146, 60)),
            [".htm"] = ("<>", Color.FromRgb(251, 146, 60)),
            [".xml"] = ("<>", Color.FromRgb(251, 146, 60)),
            [".xaml"] = ("<>", Color.FromRgb(96, 170, 255)),
            [".css"] = ("#", Color.FromRgb(96, 170, 255)),
            [".py"] = ("PY", Color.FromRgb(96, 170, 255)),
            [".md"] = ("i", Color.FromRgb(96, 170, 255)),
            [".txt"] = ("≡", Color.FromRgb(145, 151, 167)),
            [".pdf"] = ("PDF", Color.FromRgb(242, 117, 119)),
            [".csproj"] = ("◆", Color.FromRgb(167, 139, 250)),
            [".slnx"] = ("◆", Color.FromRgb(167, 139, 250)),
            [".sln"] = ("◆", Color.FromRgb(167, 139, 250)),
            [".props"] = ("◆", Color.FromRgb(167, 139, 250)),
            [".gitignore"] = ("◆", Color.FromRgb(145, 151, 167)),
            [".png"] = ("▣", Color.FromRgb(80, 200, 151)),
            [".jpg"] = ("▣", Color.FromRgb(80, 200, 151)),
            [".jpeg"] = ("▣", Color.FromRgb(80, 200, 151)),
            [".svg"] = ("▣", Color.FromRgb(80, 200, 151)),
            [".ico"] = ("▣", Color.FromRgb(80, 200, 151)),
        };

    public event Action<string>? FileOpenRequested;
    public event Action<string>? CurrentPathChanged;

    private readonly TreeView _tree = new()
    {
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Foreground = Theme.Text,
        Padding = new Thickness(0, 4, 4, 8)
    };

    private string? _currentPath;
    private readonly HashSet<string> _loadingPaths = new(StringComparer.OrdinalIgnoreCase);

    public string? CurrentPath => _currentPath;

    /// <summary>Dossier actuellement ouvert dans l'explorateur (null si aucun).</summary>
    public string? CurrentFolder => _currentPath;

    public ExplorerView()
    {
        var openButton = new Button
        {
            Content = "Ouvrir un dossier",
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 4, 0),
            Foreground = Theme.Text,
            Background = Theme.Surface,
            BorderBrush = Theme.Border,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            FontSize = 12,
            MinHeight = 30
        };

        openButton.Click += (_, _) => ChooseFolder();

        var refreshButton = new Button
        {
            Content = SvgIconFactory.Create("refresh", 12),
            ToolTip = "Actualiser l'explorateur",
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Theme.Muted,
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Margin = new Thickness(6, 0, 0, 0)
        };

        refreshButton.MouseEnter += (_, _) => refreshButton.Background = Theme.SurfaceHover;
        refreshButton.MouseLeave += (_, _) => refreshButton.Background = Brushes.Transparent;
        refreshButton.Click += (_, _) => Refresh();

        var header = new DockPanel
        {
            Margin = new Thickness(8, 2, 8, 8),
            VerticalAlignment = VerticalAlignment.Center
        };

        DockPanel.SetDock(refreshButton, Dock.Right);
        header.Children.Add(refreshButton);
        header.Children.Add(openButton);

        DockPanel.SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(_tree);

        _tree.SelectedItemChanged += (_, _) =>
        {
            if (_tree.SelectedItem is TreeViewItem item &&
                item.Tag is string path &&
                File.Exists(path))
            {
                FileOpenRequested?.Invoke(path);
            }
        };

        _tree.AddHandler(
            TreeViewItem.ExpandedEvent,
            new RoutedEventHandler(OnItemExpanded));
    }

    private static StackPanel CreateHeader(string text, string icon, bool emphasize = false)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        panel.Children.Add(SvgIconFactory.Create(icon, 16));
        panel.Children.Add(CreateLabel(
            text,
            emphasize ? 14 : 13,
            emphasize ? FontWeights.SemiBold : FontWeights.Normal));

        return panel;
    }

    /// <summary>En-tête d'un fichier : pastille colorée selon l'extension + nom.</summary>
    private static StackPanel CreateFileHeader(string path)
    {
        string name = Path.GetFileName(path);
        string ext = Path.GetExtension(path);

        // ".gitignore" n'a pas d'extension pour .NET : on utilise le nom complet
        string key = string.IsNullOrEmpty(ext) ? name : ext;

        if (!FileBadges.TryGetValue(key, out var badge))
            return CreateHeader(name, "file");

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        panel.Children.Add(new TextBlock
        {
            Text = badge.Label,
            Foreground = new SolidColorBrush(badge.Color),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Width = 22,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });

        panel.Children.Add(CreateLabel(name));
        return panel;
    }

    private static TextBlock CreateLabel(
        string text,
        double fontSize = 13,
        FontWeight? fontWeight = null) => new()
    {
        Text = text,
        Foreground = Theme.Text,
        FontSize = fontSize,
        FontWeight = fontWeight ?? FontWeights.Normal,
        Margin = new Thickness(5, 1, 0, 1),
        VerticalAlignment = VerticalAlignment.Center
    };

    public void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) ||
            !Directory.Exists(path))
        {
            return;
        }

        _currentPath = Path.GetFullPath(path);
        _tree.Items.Clear();

        var root = CreateNode(_currentPath, isDirectory: true);
        root.IsExpanded = true;
        _tree.Items.Add(root);

        CurrentPathChanged?.Invoke(_currentPath);
    }

    public void Refresh()
    {
        if (_currentPath is not null)
            OpenFolder(_currentPath);
    }

    public void ChooseFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Sélectionner un dossier"
        };

        if (dialog.ShowDialog() == true)
            OpenFolder(dialog.FolderName);
    }

    private static TreeViewItem CreateNode(string path, bool isDirectory, int depth = 0)
    {
        var node = new TreeViewItem
        {
            Header = isDirectory
                ? CreateHeader(Path.GetFileName(path), "folder", depth == 0)
                : CreateFileHeader(path),
            Tag = path,
            Foreground = Theme.Text,
            Padding = new Thickness(0, 2, 4, 2),
            Margin = new Thickness(depth > 0 ? -2 : 0, 0, 0, 0)
        };

        if (isDirectory)
            node.Items.Add(new TreeViewItem { Tag = Placeholder });

        return node;
    }

    private async void OnItemExpanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not TreeViewItem item ||
            item.Tag is not string path ||
            !Directory.Exists(path))
        {
            return;
        }

        if (item.Items.Count != 1 ||
            item.Items[0] is not TreeViewItem child ||
            child.Tag as string != Placeholder)
        {
            return;
        }

        var view = sender as DependencyObject;
        var explorer = FindExplorer(view);

        if (explorer is null || !explorer._loadingPaths.Add(path))
            return;

        item.Items.Clear();
        item.Items.Add(new TreeViewItem
        {
            Header = CreateLabel("Chargement..."),
            IsEnabled = false
        });

        try
        {
            var entries = await Task.Run(() => ReadEntries(path));
            item.Items.Clear();

            int depth = GetDepth(item);
            foreach (var dir in entries.Directories)
                item.Items.Add(CreateNode(dir, isDirectory: true, depth + 1));

            foreach (var file in entries.Files)
                item.Items.Add(CreateNode(file, isDirectory: false, depth + 1));
        }
        catch (Exception ex) when (
            ex is UnauthorizedAccessException or
            SecurityException or
            IOException)
        {
            item.Items.Add(new TreeViewItem
            {
                Header = CreateLabel("(Accès refusé)"),
                IsEnabled = false
            });
        }
        finally
        {
            explorer._loadingPaths.Remove(path);
        }
    }

    private static (List<string> Directories, List<string> Files) ReadEntries(string path)
    {
        var directories = Directory.GetDirectories(path)
            .Where(d => !Ignored.Contains(Path.GetFileName(d)))
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var files = Directory.GetFiles(path)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (directories, files);
    }

    private static ExplorerView? FindExplorer(DependencyObject? current)
    {
        while (current is not null && current is not ExplorerView)
            current = LogicalTreeHelper.GetParent(current);

        return current as ExplorerView;
    }

    private static int GetDepth(TreeViewItem item)
    {
        int depth = 0;
        DependencyObject? parent = item.Parent;
        while (parent is TreeViewItem parentItem)
        {
            depth++;
            parent = parentItem.Parent;
        }

        return depth;
    }
}
