using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility.Raii;
using Lumina.Text.ReadOnly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using XIVRusUpdater.Core.Resource;
using XIVRusUpdater.Utils;

namespace XIVRusUpdater.Windows.Debug.Widgets;

public class XRTReaderWIdget : IDebugWindowWidget
{
    public string DisplayName { get; init; } = "XRT Reader";
    public bool Ready { get; set; }

    private readonly FileDialogManager _fileDialog = new();

    private FileResource? _resource;

    public void Draw()
    {
        if (!Ready)
            return;

        DrawFileSelector();

        _fileDialog.Draw();

        if (_resource == null)
            return;

        DrawTable();
    }

    public void Load()
    {
        Ready = true;
    }

    private void DrawFileSelector()
    {
        if (ImGui.Button("Open XRT"))
        {
            _fileDialog.OpenFileDialog("Open XRT File",".xrt", OnFileSelected);
        }

    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnFileSelected(bool success, string path)
    {
        if (!success || string.IsNullOrEmpty(path))
            return;

        _resource = new FileResource(path, ResourceFormat.Xrt);
    }

    private void DrawTable()
    {
        var rows = _resource!.Rows;

        var columnCount = rows.First().Value.Count();

        const float defaultWidth = 400.0f;

        using (var table = ImRaii.Table("##XrtTable", columnCount + 1, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY))
        {
            if (!table)
                return;

            ImGui.TableSetupColumn("Row ID", ImGuiTableColumnFlags.WidthFixed, 120f);

            for (var column = 0; column < columnCount; column++)
            {
                ImGui.TableSetupColumn($"#{column}", ImGuiTableColumnFlags.WidthFixed, defaultWidth);
            }

            ImGui.TableHeadersRow();

            foreach (var (rowId, columns) in rows)
            {
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(rowId.ToString());

                for (var column = 0; column < columnCount; column++)
                {
                    ImGui.TableNextColumn();

                    if (column >= columns.Length)
                    {
                        ImGui.TextDisabled("-");
                        continue;
                    }

                    var value = new ReadOnlySeString(columns[column].Bytes[..^1]).ToMacroString();
                    
                    ImGui.TextWrapped(value);
                }
            }
        }
    }
}
