using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Eto.Forms;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Input.Custom;
using Rhino.UI;

// Runs only in an explicitly named, empty scratch document. All nested native
// picker callbacks stay in C#, avoiding Python's GIL across the modal event loop.
namespace PipeStudio.Validation
{
public static class NativeUiChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static object Field(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => target.GetType().GetMethod(name, Private).Invoke(target, args);
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static RhinoObject[] Live(RhinoDoc doc) => doc.Objects.GetObjectList(ObjectType.AnyObject).ToArray();
    private static void RequireScratch(RhinoDoc doc, bool empty = false)
    {
        Check(doc == RhinoDoc.ActiveDoc, "Active document changed; UI automation stopped");
        Check(Path.GetFileName(doc.Path) == "pipestudio-ui-empty.3dm", "Scratch filename safeguard rejected document");
        if (empty) Check(Live(doc).Length == 0, "Scratch document must have no live objects");
    }
    private static void OnUi(Action action)
    {
        // Explicit completion also covers hosts where InvokeOnUiThread queues
        // work rather than returning after the delegate finishes.
        Exception failure = null;
        using (var finished = new System.Threading.ManualResetEventSlim())
        {
            RhinoApp.InvokeOnUiThread(new Action(() => {
                try { action(); }
                catch (Exception ex) { failure = ex; }
                finally { finished.Set(); }
            }));
            if (!finished.Wait(TimeSpan.FromSeconds(60)))
                throw new TimeoutException("Native UI validation did not finish on the UI thread");
        }
        if (failure != null) throw new InvalidOperationException("UI-thread validation failed", failure);
    }
    private static Dialog Panel(Assembly assembly, RhinoDoc doc)
        => (Dialog)Activator.CreateInstance(assembly.GetType("PipeStudio.StudioDialog", true), Private,
            null, new object[] { doc }, null);
    private static void Cleanup(RhinoDoc doc)
    {
        // Always use the originally guarded document reference, never ActiveDoc.
        // A renamed scratch document is no longer ours to clean up.
        if (Path.GetFileName(doc.Path) != "pipestudio-ui-empty.3dm") return;
        uint undo = doc.BeginUndoRecord("Native UI test cleanup");
        try { foreach (var obj in Live(doc)) doc.Objects.Delete(obj.Id, true); }
        finally { if (undo != 0) doc.EndUndoRecord(undo); doc.Views.Redraw(); }
    }
    private static List<Guid> Sources(RhinoDoc doc, int count)
    {
        var ids = new List<Guid>();
        uint undo = doc.BeginUndoRecord("Native UI test sources");
        try
        {
            for (int i = 0; i < count; ++i)
                ids.Add(doc.Objects.AddLine(new Point3d(0, i * 10, 0), new Point3d(20, i * 10, 0)));
        }
        finally { if (undo != 0) doc.EndUndoRecord(undo); }
        Check(ids.All(id => id != Guid.Empty), "Could not create scratch rails");
        return ids;
    }

    // Product-independent control: no panel, no Pipe Studio reflection or
    // geometry. This identifies hosts whose running script owns undo state.
    public static void RunUndoControl(RhinoDoc doc, string reportPath)
    {
        if (RhinoApp.InvokeRequired) { OnUi(() => RunUndoControl(doc, reportPath)); return; }
        var report = new List<string>();
        bool ownsScratch = false;
        Action<string> state = label => {
            report.Add(label + ": live=" + Live(doc).Length
                + " record=" + doc.CurrentUndoRecordSerialNumber
                + " enabled=" + doc.UndoRecordingEnabled
                + " active=" + doc.UndoRecordingIsActive
                + " appInCommand=" + RhinoApp.InCommand
                + " invokeRequired=" + RhinoApp.InvokeRequired
                + " etoMainThread=" + Eto.Threading.Thread.IsMainThread
                + " docInCommand=" + doc.InCommand(false));
            File.WriteAllLines(reportPath, report);
        };
        try
        {
            RequireScratch(doc, true);
            ownsScratch = true;
            state("start");
            uint record = doc.BeginUndoRecord("Independent native undo control");
            report.Add("BeginUndoRecord returned " + record);
            state("after begin");
            Guid id;
            try { id = doc.Objects.AddLine(Point3d.Origin, new Point3d(20, 0, 0)); }
            finally { if (record != 0) doc.EndUndoRecord(record); }
            state("after add/end");
            bool undo = doc.Undo(); report.Add("Undo returned " + undo);
            state("after undo");
            bool absent = !Live(doc).Any(obj => obj.Id == id);
            bool redo = doc.Redo(); report.Add("Redo returned " + redo);
            state("after redo");
            bool restored = Live(doc).Any(obj => obj.Id == id);
            report.Add(undo && absent && redo && restored ? "CONTROL PASS"
                : "CONTROL FAIL: running host/script cannot demonstrate ordinary native Undo/Redo; product undo result is inconclusive");
            File.WriteAllLines(reportPath, report);
        }
        catch (Exception ex) { report.Add("CONTROL ERROR: " + ex); File.WriteAllLines(reportPath, report); }
        finally { if (ownsScratch) Cleanup(doc); }
    }

    public static void Run(Assembly pipeAssembly, RhinoDoc doc, string reportPath)
    {
        if (RhinoApp.InvokeRequired) { OnUi(() => Run(pipeAssembly, doc, reportPath)); return; }
        var report = new List<string>();
        report.Add("invokeRequired=" + RhinoApp.InvokeRequired + " etoMainThread=" + Eto.Threading.Thread.IsMainThread);
        Exception failure = null;
        bool ownsScratch = false;
        try
        {
            RequireScratch(doc, true);
            ownsScratch = true;
            foreach (Action test in new Action[] {
                () => Picker(pipeAssembly, doc, report),
                () => CreateUndo(pipeAssembly, doc, 1, report),
                () => CreateUndo(pipeAssembly, doc, 200, report) })
            {
                try { RequireScratch(doc, true); test(); }
                catch (Exception ex) { failure = failure ?? ex; report.Add("FAIL: " + ex); }
                finally { Cleanup(doc); File.WriteAllLines(reportPath, report); }
            }
            report.Add(failure == null ? "PASS (scripted acceptance may require manual check as recorded)" : "FAIL");
        }
        catch (Exception ex) { failure = ex; report.Add("FAIL: " + ex); }
        finally
        {
            if (ownsScratch) Cleanup(doc);
            File.WriteAllLines(reportPath, report);
        }
        if (failure != null) throw new InvalidOperationException("Native UI validation failed; see " + reportPath, failure);
    }

    private static void Picker(Assembly assembly, RhinoDoc doc, List<string> report)
    {
        RequireScratch(doc, true);
        var sources = Sources(doc, 2);
        uint serial = doc.RuntimeSerialNumber;
        using (var panel = Panel(assembly, doc))
        using (var outer = new UITimer { Interval = .2 })
        using (var inner = new UITimer { Interval = .1 })
        using (var watchdog = new System.Threading.Timer(_ => RhinoApp.PostCancelEvent(serial),
            null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite))
        {
            var rails = (List<Guid>)Field(panel, "rails");
            rails.Add(sources[0]);
            Call(panel, "RebuildPreview");
            int phase = 0;
            bool injected = false;
            DateTime started = DateTime.UtcNow;
            Exception failure = null;
            inner.Elapsed += (sender, args) =>
            {
                try
                {
                    if (!(bool)Field(panel, "picking")) return;
                    if (DateTime.UtcNow - started > TimeSpan.FromSeconds(5))
                        throw new TimeoutException("Native picker did not complete phase " + phase);
                    if (injected) return;
                    Check(!(bool)Field(panel, "preview").GetType().GetProperty("Enabled").GetValue(Field(panel, "preview")), "Preview enabled during picking");
                    object preview = Field(panel, "preview");
                    object previous = Field(preview, "Batch");
                    Call(panel, "QueuePreview"); Call(panel, "RebuildPreview");
                    Check(ReferenceEquals(previous, Field(preview, "Batch")), "Preview rebuilt during picker");
                    injected = true;
                    RhinoApp.PostCancelEvent(doc.RuntimeSerialNumber);
                }
                catch (Exception ex)
                {
                    failure = ex;
                    RhinoApp.PostCancelEvent(doc.RuntimeSerialNumber);
                }
            };
            outer.Elapsed += (sender, args) =>
            {
                outer.Stop();
                try
                {
                    RequireScratch(doc);
                    if (phase == 2) { panel.Close(); return; }
                    Guid previous = rails[0];
                    doc.Objects.UnselectAll(); doc.Objects.Select(sources[1]);
                    injected = false; started = DateTime.UtcNow; inner.Start();
                    watchdog.Change(5000, 500);
                    Call(panel, "PickObjects", new Action(() => Call(panel, "SelectRails")));
                    watchdog.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
                    inner.Stop();
                    if (failure != null) throw failure;
                    Check(injected, "Picker returned without entering interactive selection");
                    Check(!(bool)Field(panel, "picking"), "Picker state not restored");
                    Check(rails.Count == 1 && rails[0] == previous, "Picker cancellation changed rails");
                    var preview = Field(panel, "preview");
                    Check((bool)preview.GetType().GetProperty("Enabled").GetValue(preview), "Preview not restored");
                    report.Add("picker phase " + phase + " cancel PASS");
                    failure = null;
                    ++phase; outer.Start();
                }
                catch (Exception ex) { failure = ex; watchdog.Change(-1, -1); inner.Stop(); panel.Close(); }
            };
            panel.Shown += (sender, args) => outer.Start();
            try { panel.ShowSemiModal(doc, RhinoEtoApp.MainWindowForDocument(doc)); }
            finally { watchdog.Change(-1, -1); outer.Stop(); inner.Stop(); Call(panel, "ClearPreview"); }
            if (failure != null) throw failure;
            Check(phase == 2, "Picker panel closed before completing checks");
            report.Add("Successful mouse acceptance remains a manual check");
        }
    }

    private static void CreateUndo(Assembly assembly, RhinoDoc doc, int count, List<string> report)
    {
        RequireScratch(doc, true);
        Check(Live(doc).Length == 0, "Create case did not start empty");
        var sources = Sources(doc, count);
        var crc = sources.ToDictionary(id => id, id => doc.Objects.FindId(id).Geometry.DataCRC(0));
        int layer = doc.Layers.CurrentLayerIndex;
        Exception failure = null;
        using (var panel = Panel(assembly, doc))
        using (var timer = new UITimer { Interval = .2 })
        {
            ((DropDown)Field(panel, "kind")).SelectedIndex = 3; // Rectangle
            ((List<Guid>)Field(panel, "rails")).AddRange(sources);
            timer.Elapsed += (sender, args) =>
            {
                timer.Stop();
                try { RequireScratch(doc); Call(panel, "CreateMembers"); }
                catch (Exception ex) { failure = ex; panel.Close(); }
                if (!(bool)panel.GetType().GetProperty("Created", Private).GetValue(panel))
                { failure = failure ?? new InvalidOperationException("Creation did not succeed"); panel.Close(); }
            };
            panel.Shown += (sender, args) => timer.Start();
            try { panel.ShowSemiModal(doc, RhinoEtoApp.MainWindowForDocument(doc)); }
            finally { timer.Stop(); Call(panel, "ClearPreview"); }
        }
        if (failure != null) throw failure;
        var members = Live(doc).Where(obj => !sources.Contains(obj.Id)).ToArray();
        Check(members.Length == count, "Wrong created object count " + members.Length);
        foreach (var obj in members)
        {
            var brep = obj.Geometry as Brep;
            Check(brep != null && brep.IsValid && brep.IsSolid, "Created invalid/open geometry");
            Check(obj.Attributes.LayerIndex == layer, "Wrong output layer");
            Check(obj.Attributes.GetUserString("PipeStudio.Profile") == "Rectangle", "Missing profile metadata");
            Check(Guid.TryParse(obj.Attributes.GetUserString("PipeStudio.Rail"), out Guid rail) && sources.Contains(rail), "Wrong rail metadata");
        }
        foreach (var id in sources) Check(doc.Objects.FindId(id).Geometry.DataCRC(0) == crc[id], "Source geometry changed");
        Check(doc.Undo(), "Undo returned false");
        Check(Live(doc).Length == count && sources.All(id => doc.Objects.FindId(id) != null), "One Undo did not remove just created members");
        Check(doc.Redo(), "Redo returned false");
        Check(Live(doc).Length == count * 2, "Redo did not restore members");
        foreach (var id in sources) Check(doc.Objects.FindId(id).Geometry.DataCRC(0) == crc[id], "Source changed after Undo/Redo");
        report.Add("Create/Undo/Redo " + count + " rails PASS");
    }
}
}
