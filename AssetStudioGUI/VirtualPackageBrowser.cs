using AssetStudio;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static AssetStudioGUI.Studio;

namespace AssetStudioGUI
{
    partial class AssetStudioGUIForm
    {
        private const string DummyNodeMarker = "__DUMMY__";
        private const string PkgSearchPlaceholder = " Search path (e.g. 1010, Portrait, UI, .png) & press Enter... ";

        private TabPage packageTreeTabPage;
        private TreeView packageTreeView;
        private TextBox packageSearchBox;
        private Button packageClearButton;
        private ContextMenuStrip packageTreeContextMenu;

        private YooVirtualIndex _virtualIndex;
        private VirtualFolderNode _virtualRootNode;
        private bool _isLoadingVirtualSelection;

        private sealed class VirtualFolderNode
        {
            public string Name;
            public string FullPath;
            public SortedDictionary<string, VirtualFolderNode> SubFolders = new SortedDictionary<string, VirtualFolderNode>(StringComparer.OrdinalIgnoreCase);
            public List<int> FileEntryIndices = new List<int>();
            public int TotalDescendantFiles;
        }

        private sealed class VirtualFileTag
        {
            public int EntryIndex;
        }

        private void InitVirtualPackageBrowser()
        {
            packageTreeTabPage = new TabPage("Package Tree")
            {
                Name = "packageTreeTabPage",
                Padding = new Padding(3),
                UseVisualStyleBackColor = true,
            };

            var topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
            };

            packageClearButton = new Button
            {
                Dock = DockStyle.Right,
                Width = 28,
                Text = "×",
                FlatStyle = FlatStyle.System,
            };
            packageClearButton.Click += (s, e) =>
            {
                packageSearchBox.Text = PkgSearchPlaceholder;
                packageSearchBox.ForeColor = SystemColors.GrayText;
                RebuildVirtualTreeUI(null);
            };

            packageSearchBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Text = PkgSearchPlaceholder,
                ForeColor = SystemColors.GrayText,
            };
            packageSearchBox.Enter += (s, e) =>
            {
                if (packageSearchBox.Text == PkgSearchPlaceholder)
                {
                    packageSearchBox.Text = string.Empty;
                    packageSearchBox.ForeColor = SystemColors.WindowText;
                }
            };
            packageSearchBox.Leave += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(packageSearchBox.Text))
                {
                    packageSearchBox.Text = PkgSearchPlaceholder;
                    packageSearchBox.ForeColor = SystemColors.GrayText;
                }
            };
            packageSearchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    var q = packageSearchBox.Text == PkgSearchPlaceholder ? null : packageSearchBox.Text.Trim();
                    RebuildVirtualTreeUI(q);
                }
            };

            topPanel.Controls.Add(packageSearchBox);
            topPanel.Controls.Add(packageClearButton);

            packageTreeContextMenu = new ContextMenuStrip();
            var loadWithDepsItem = new ToolStripMenuItem("Load Selected (with dependencies)");
            loadWithDepsItem.Click += async (s, e) => await LoadSelectedVirtualNodeAsync(includeDependencies: true);
            var loadSelfOnlyItem = new ToolStripMenuItem("Load Selected (self bundle only)");
            loadSelfOnlyItem.Click += async (s, e) => await LoadSelectedVirtualNodeAsync(includeDependencies: false);
            var copyPathItem = new ToolStripMenuItem("Copy Virtual Path");
            copyPathItem.Click += (s, e) =>
            {
                var p = GetVirtualNodePath(packageTreeView.SelectedNode);
                if (!string.IsNullOrEmpty(p))
                    Clipboard.SetText(p);
            };
            packageTreeContextMenu.Items.AddRange(new ToolStripItem[] { loadWithDepsItem, loadSelfOnlyItem, new ToolStripSeparator(), copyPathItem });

            packageTreeView = new TreeView
            {
                Dock = DockStyle.Fill,
                HideSelection = false,
                ShowLines = true,
                ShowPlusMinus = true,
                ShowRootLines = true,
                ContextMenuStrip = packageTreeContextMenu,
            };
            packageTreeView.BeforeExpand += PackageTreeView_BeforeExpand;
            packageTreeView.NodeMouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Right)
                    packageTreeView.SelectedNode = e.Node;
            };
            packageTreeView.NodeMouseDoubleClick += async (s, e) =>
            {
                if (e.Node?.Tag is VirtualFileTag fileTag)
                {
                    await LoadVirtualEntriesAsync(new[] { fileTag.EntryIndex }, includeDependencies: true, autoPreviewPath: _virtualIndex?.Entries[fileTag.EntryIndex].VirtualPath);
                }
            };

            packageTreeTabPage.Controls.Add(packageTreeView);
            packageTreeTabPage.Controls.Add(topPanel);
            tabControl1.TabPages.Add(packageTreeTabPage);
        }

        private void ClearVirtualPackageTree()
        {
            _virtualIndex = null;
            _virtualRootNode = null;
            packageTreeView?.Nodes.Clear();
        }

        private async Task LoadFolderAsVirtualTreeAsync(string folderPath)
        {
            ResetForm(clearVirtualTree: true);
            openDirectoryBackup = folderPath;
            saveDirectoryBackup = folderPath;

            StatusStripUpdate("Building virtual package tree (FModel mode)...");
            YooVirtualIndex idx = null;
            try
            {
                idx = await Task.Run(() => YooVirtualIndex.BuildFromFolder(folderPath));
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to build virtual package index: {ex.Message}");
                return;
            }

            _virtualIndex = idx;
            RebuildVirtualTreeUI(null);
            tabControl1.SelectedTab = packageTreeTabPage;

            var modeName = idx.IsYooManifest ? "YooAsset Virtual Tree" : "Folder File Tree";
            var msg = $"[{modeName}] Indexed {idx.Entries.Length:N0} files in RAM (0 bundles unpacked). Double-click a file or right-click a folder to load.";
            Logger.Info(msg);
            StatusStripUpdate(msg);
        }

        private void RebuildVirtualTreeUI(string filterQuery)
        {
            if (_virtualIndex == null || packageTreeView == null)
                return;

            var entries = _virtualIndex.Entries;
            string[] tokens = null;
            if (!string.IsNullOrWhiteSpace(filterQuery))
            {
                tokens = filterQuery.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            }

            const int MaxFilteredMatches = 3000;
            var matchedCount = 0;

            var root = new VirtualFolderNode { Name = "Root", FullPath = "" };
            for (var i = 0; i < entries.Length; i++)
            {
                var vpath = entries[i].VirtualPath;
                if (string.IsNullOrEmpty(vpath))
                    continue;

                if (tokens != null)
                {
                    var allMatch = true;
                    for (var t = 0; t < tokens.Length; t++)
                    {
                        if (vpath.IndexOf(tokens[t], StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            allMatch = false;
                            break;
                        }
                    }
                    if (!allMatch)
                        continue;

                    matchedCount++;
                    if (matchedCount > MaxFilteredMatches)
                        continue;
                }

                InsertIntoFolderTree(root, vpath, i);
            }

            _virtualRootNode = root;

            packageTreeView.BeginUpdate();
            packageTreeView.Nodes.Clear();
            PopulateChildTreeNodes(packageTreeView.Nodes, root);

            // Auto-expand single-chain top folders (e.g. Assets -> Arts) for immediate convenience
            var curNodes = packageTreeView.Nodes;
            var depth = 0;
            while (curNodes.Count == 1 && depth < 3 && curNodes[0].Tag is VirtualFolderNode)
            {
                curNodes[0].Expand();
                curNodes = curNodes[0].Nodes;
                depth++;
            }
            if (tokens != null && matchedCount <= 80)
            {
                ExpandAllSafe(packageTreeView.Nodes, maxDepth: 6);
            }

            packageTreeView.EndUpdate();

            if (tokens != null)
            {
                var capNote = matchedCount > MaxFilteredMatches ? $" (showing first {MaxFilteredMatches:N0})" : "";
                StatusStripUpdate($"Filter matched {matchedCount:N0} files{capNote}. Double-click any file to preview.");
            }
        }

        private static void InsertIntoFolderTree(VirtualFolderNode root, string virtualPath, int entryIndex)
        {
            var cur = root;
            cur.TotalDescendantFiles++;
            var start = 0;
            while (true)
            {
                var slash = virtualPath.IndexOf('/', start);
                if (slash < 0)
                {
                    cur.FileEntryIndices.Add(entryIndex);
                    break;
                }

                if (slash > start)
                {
                    var part = virtualPath.Substring(start, slash - start);
                    if (!cur.SubFolders.TryGetValue(part, out var next))
                    {
                        next = new VirtualFolderNode
                        {
                            Name = part,
                            FullPath = string.IsNullOrEmpty(cur.FullPath) ? part : $"{cur.FullPath}/{part}",
                        };
                        cur.SubFolders[part] = next;
                    }
                    cur = next;
                    cur.TotalDescendantFiles++;
                }
                start = slash + 1;
            }
        }

        private void PackageTreeView_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            var node = e.Node;
            if (node == null || !(node.Tag is VirtualFolderNode folder))
                return;

            if (node.Nodes.Count == 1 && node.Nodes[0].Text == DummyNodeMarker)
            {
                packageTreeView.BeginUpdate();
                node.Nodes.Clear();
                PopulateChildTreeNodes(node.Nodes, folder);
                packageTreeView.EndUpdate();
            }
        }

        private void PopulateChildTreeNodes(TreeNodeCollection targetNodes, VirtualFolderNode folder)
        {
            foreach (var kv in folder.SubFolders)
            {
                var sub = kv.Value;
                var dirNode = new TreeNode($"{sub.Name} ({sub.TotalDescendantFiles:N0})")
                {
                    Tag = sub,
                };
                if (sub.SubFolders.Count > 0 || sub.FileEntryIndices.Count > 0)
                {
                    dirNode.Nodes.Add(new TreeNode(DummyNodeMarker));
                }
                targetNodes.Add(dirNode);
            }

            if (_virtualIndex == null)
                return;

            var entries = _virtualIndex.Entries;
            foreach (var idx in folder.FileEntryIndices)
            {
                var vp = entries[idx].VirtualPath;
                var lastSlash = vp.LastIndexOf('/');
                var fileName = lastSlash >= 0 ? vp.Substring(lastSlash + 1) : vp;
                var fileNode = new TreeNode(fileName)
                {
                    Tag = new VirtualFileTag { EntryIndex = idx },
                };
                targetNodes.Add(fileNode);
            }
        }

        private static void ExpandAllSafe(TreeNodeCollection nodes, int maxDepth)
        {
            if (maxDepth <= 0)
                return;
            foreach (TreeNode n in nodes)
            {
                if (n.Tag is VirtualFolderNode)
                {
                    n.Expand();
                    ExpandAllSafe(n.Nodes, maxDepth - 1);
                }
            }
        }

        private string GetVirtualNodePath(TreeNode node)
        {
            if (node == null)
                return null;
            if (node.Tag is VirtualFolderNode fn)
                return fn.FullPath;
            if (node.Tag is VirtualFileTag ft && _virtualIndex != null)
                return _virtualIndex.Entries[ft.EntryIndex].VirtualPath;
            return null;
        }

        private async Task LoadSelectedVirtualNodeAsync(bool includeDependencies)
        {
            var node = packageTreeView?.SelectedNode;
            if (node == null || _virtualIndex == null)
                return;

            if (node.Tag is VirtualFileTag ft)
            {
                await LoadVirtualEntriesAsync(new[] { ft.EntryIndex }, includeDependencies, _virtualIndex.Entries[ft.EntryIndex].VirtualPath);
            }
            else if (node.Tag is VirtualFolderNode folder)
            {
                var collected = new List<int>();
                CollectFolderEntries(folder, collected, limit: 250);
                if (collected.Count == 0)
                    return;
                await LoadVirtualEntriesAsync(collected, includeDependencies, autoPreviewPath: null, switchToAssetList: true);
            }
        }

        private static void CollectFolderEntries(VirtualFolderNode folder, List<int> output, int limit)
        {
            foreach (var idx in folder.FileEntryIndices)
            {
                if (output.Count >= limit)
                    return;
                output.Add(idx);
            }
            foreach (var sub in folder.SubFolders.Values)
            {
                if (output.Count >= limit)
                    return;
                CollectFolderEntries(sub, output, limit);
            }
        }

        private async Task LoadVirtualEntriesAsync(
            IReadOnlyList<int> entryIndices,
            bool includeDependencies,
            string autoPreviewPath,
            bool switchToAssetList = false)
        {
            if (_isLoadingVirtualSelection || _virtualIndex == null || entryIndices.Count == 0)
                return;

            _isLoadingVirtualSelection = true;
            try
            {
                var slices = _virtualIndex.ResolveSlices(entryIndices, includeDependencies, maxBundles: 120);
                if (slices.Count == 0)
                {
                    StatusStripUpdate("No matching local bundle pack (.r) found for this virtual entry.");
                    return;
                }

                ResetForm(clearVirtualTree: false);

                // Temporarily enable full scene hierarchy for small on-demand selections so rigged FBX models work out-of-the-box!
                var prevBuildTree = assetsManager.Options.BuildSceneHierarchy;
                var enableTreeForSelection = slices.Count <= 80 || prevBuildTree;
                assetsManager.Options.BuildSceneHierarchy = enableTreeForSelection;
                try
                {
                    await Task.Run(() => assetsManager.LoadBundleSlices(slices));
                    await BuildAssetStructuresAsync();
                }
                finally
                {
                    assetsManager.Options.BuildSceneHierarchy = prevBuildTree;
                }

                if (!string.IsNullOrEmpty(autoPreviewPath) && visibleAssets.Count > 0)
                {
                    var targetStem = Path.GetFileNameWithoutExtension(autoPreviewPath);
                    var bestIdx = visibleAssets.FindIndex(a =>
                        (!string.IsNullOrEmpty(a.Container) && a.Container.Equals(autoPreviewPath, StringComparison.OrdinalIgnoreCase)) ||
                        string.Equals(a.Text, targetStem, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a.Text, Path.GetFileName(autoPreviewPath), StringComparison.OrdinalIgnoreCase));

                    if (bestIdx < 0)
                    {
                        bestIdx = visibleAssets.FindIndex(a =>
                            a.Type == ClassIDType.Texture2D || a.Type == ClassIDType.Sprite || a.Type == ClassIDType.Mesh || a.Type == ClassIDType.AudioClip || a.Type == ClassIDType.TextAsset);
                    }

                    if (bestIdx >= 0)
                    {
                        var item = visibleAssets[bestIdx];
                        lastSelectedItem = item;
                        if (enablePreview.Checked)
                        {
                            PreviewAsset(item);
                        }
                    }
                }

                if (switchToAssetList)
                {
                    tabControl1.SelectedTab = tabPage2;
                }

                StatusStripUpdate($"Loaded {slices.Count} bundle slice(s) ({visibleAssets.Count} assets). Switch to 'Scene Hierarchy' for FBX or 'Asset List' to batch export.");
            }
            finally
            {
                _isLoadingVirtualSelection = false;
            }
        }
    }
}
