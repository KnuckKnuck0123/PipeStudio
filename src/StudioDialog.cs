using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Eto.Drawing;
using Eto.Forms;
using Rhino;
using Rhino.DocObjects;
using Rhino.Input.Custom;
using Rhino.UI;

namespace PipeStudio
{
    internal sealed class StudioDialog : Dialog
    {
        private const int MaxBatchCurves = 2000;
        private const int PreviewCurves = 200;
        private readonly RhinoDoc document;
        private readonly StudioPreview preview;
        private readonly List<Guid> rails = new List<Guid>();
        private readonly DropDown kind = new DropDown { DataStore = ProfileCatalog.Names, SelectedIndex = 0 };
        private readonly DropDown lumber = new DropDown { DataStore = ProfileCatalog.LumberSizes, SelectedIndex = 9 };
        private readonly DropDown placement = new DropDown { DataStore = new[] { "Centered", "Inside (infill)", "Outside (frame)" }, SelectedIndex = 0 };
        private readonly NumericStepper width = Number(2, 0.000001, 1000000);
        private readonly NumericStepper height = Number(4, 0.000001, 1000000);
        private readonly NumericStepper thickness = Number(0.125, 0.000001, 1000000);
        private readonly NumericStepper lip = Number(0.5, 0, 1000000);
        private readonly NumericStepper sides = Number(6, 3, 128, 0);
        private readonly NumericStepper rotation = Number(0, -360, 360, 1);
        private readonly NumericStepper offsetX = Number(0, -1000000, 1000000);
        private readonly NumericStepper offsetY = Number(0, -1000000, 1000000);
        private readonly NumericStepper startScale = Number(1, 0.01, 100);
        private readonly NumericStepper endScale = Number(1, 0.01, 100);
        private readonly TextBox taperStations = new TextBox { Width = 165, ToolTip = "Comma-separated position:scale pairs, such as 0.25:0.5, 0.75:1.5" };
        private readonly Button selectProfile = new Button { Text = "Select profile curve(s)..." };
        private readonly Label profileLabel = new Label { Text = "No custom profile selected" };
        private readonly CheckBox cap = new CheckBox { Text = "Cap ends", Checked = true };
        private readonly CheckBox join = new CheckBox {
            Text = "Join touching members", Checked = false,
            ToolTip = "Boolean union touching closed members into solid assemblies. Separate members remain separate."
        };
        private readonly CheckBox shaded = new CheckBox { Text = "Shaded preview", Checked = true };
        private readonly Label widthLabel = new Label { Text = "Diameter" };
        private readonly Label railLabel = new Label { Text = "No curves selected" };
        private readonly Label hint = new Label { Wrap = WrapMode.Word, Width = 300 };
        private readonly Label status = new Label { Wrap = WrapMode.Word, Width = 300 };
        private readonly StackLayout settingsLayout = new StackLayout { Spacing = 6, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        private readonly List<Control> settingsRows = new List<Control>();
        private readonly Panel customRow;
        private readonly Panel lumberRow;
        private readonly Panel widthRow;
        private readonly Panel heightRow;
        private readonly Panel thicknessRow;
        private readonly Panel lipRow;
        private readonly Panel sidesRow;
        private readonly Panel rotationRow;
        private readonly Panel placementRow;
        private readonly Panel offsetXRow;
        private readonly Panel offsetYRow;
        private readonly Button create = new Button { Text = "Create members", Enabled = false };
        private readonly UITimer timer = new UITimer { Interval = 0.25 };
        private Guid customOuterId;
        private Guid customInnerId;
        private bool updating;
        private bool cleared;
        private bool closing;
        private bool picking;
        private bool documentClosed;
        private string pickError;
        internal bool Created { get; private set; }

        private static NumericStepper Number(double value, double min, double max, int decimals = 3)
            => new NumericStepper { Value = value, MinValue = min, MaxValue = max, DecimalPlaces = decimals, Width = 125 };

        private static Panel FieldRow(Control label, Control input)
        {
            var row = new DynamicLayout { Spacing = new Size(8, 0) };
            row.BeginHorizontal();
            row.Add(label, true, false);
            row.Add(input, false, false);
            row.EndHorizontal();
            return new Panel { Content = row };
        }

        internal StudioDialog(RhinoDoc doc)
        {
            document = doc;
            preview = new StudioPreview(doc);
            var version = typeof(StudioDialog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
            Title = "Pipe Studio " + version;
            Padding = new Padding(12);
            Resizable = true;
            ClientSize = new Size(420, 440);
            MinimumSize = new Size(380, 340);
            var select = new Button { Text = "Select path curves..." };
            var cancel = new Button { Text = "Cancel", Width = 80 };
            kind.Width = lumber.Width = placement.Width = 180;
            DefaultButton = create;
            AbortButton = cancel;
            var customLayout = new DynamicLayout { Spacing = new Size(0, 3) };
            customLayout.AddRow(selectProfile);
            customLayout.AddRow(profileLabel);
            customRow = new Panel { Content = customLayout };
            lumberRow = FieldRow(new Label { Text = "Lumber size" }, lumber);
            widthRow = FieldRow(widthLabel, width);
            heightRow = FieldRow(new Label { Text = "Height / depth" }, height);
            thicknessRow = FieldRow(new Label { Text = "Thickness" }, thickness);
            lipRow = FieldRow(new Label { Text = "Stud lip" }, lip);
            sidesRow = FieldRow(new Label { Text = "Polygon sides" }, sides);
            rotationRow = FieldRow(new Label { Text = "Rotation (°)" }, rotation);
            placementRow = FieldRow(new Label { Text = "Placement" }, placement);
            placement.ToolTip = "Inside and outside fit the section to a closed border. Centered also supports open paths.";
            offsetX.ToolTip = "Model units. On closed borders, positive moves inward before section rotation. Rotation changes this axis; taper does not scale the adjustment. Open paths use the local section axis.";
            offsetY.ToolTip = "Model units along the border depth direction before section rotation. Use signed values for inset/inlay; rotation changes this axis. Open paths use the local section axis.";
            offsetXRow = FieldRow(new Label { Text = "Lateral adjustment" }, offsetX);
            offsetYRow = FieldRow(new Label { Text = "Depth / inlay" }, offsetY);
            join.ToolTip = "Merge touching closed members into solids. Shared centered spans are built once; disconnected groups stay separate. A failed join retains individual members and reports an issue.";
            settingsRows.AddRange(new Control[] {
                FieldRow(new Label { Text = "Profile" }, kind), join, customRow, lumberRow,
                widthRow, heightRow, thicknessRow, lipRow, sidesRow, rotationRow,
                placementRow, offsetXRow, offsetYRow,
                FieldRow(new Label { Text = "Start scale" }, startScale),
                FieldRow(new Label { Text = "End scale" }, endScale),
                FieldRow(new Label { Text = "Taper stations" }, taperStations),
                new Label { Text = "Units: " + doc.ModelUnitSystem + " · Scale 1 = entered size" }, hint
            });
            var content = new DynamicLayout { Spacing = new Size(8, 6) };
            content.AddRow(select);
            content.AddRow(railLabel);
            content.Add(new Scrollable { Content = settingsLayout }, true, true);
            content.AddRow(FieldRow(cap, shaded));
            content.AddRow(status);
            content.AddRow(FieldRow(create, cancel));
            Content = content;

            select.Click += (s, e) => PickObjects(SelectRails);
            selectProfile.Click += (s, e) => PickObjects(SelectCustomProfile);
            create.Click += (s, e) => CreateMembers();
            cancel.Click += (s, e) => Close();
            kind.SelectedIndexChanged += (s, e) => { UpdateFields(); QueuePreview(); };
            placement.SelectedIndexChanged += (s, e) => { UpdateFields(); QueuePreview(); };
            lumber.SelectedIndexChanged += (s, e) => { ApplyLumber(); QueuePreview(); };
            foreach (var control in new[] { width, height, thickness, lip, sides, rotation, offsetX, offsetY, startScale, endScale })
                control.ValueChanged += (s, e) => QueuePreview();
            cap.CheckedChanged += (s, e) => QueuePreview();
            join.CheckedChanged += (s, e) => QueuePreview();
            taperStations.TextChanged += (s, e) => QueuePreview();
            shaded.CheckedChanged += (s, e) => { preview.Shaded = shaded.Checked == true; document.Views.Redraw(); };
            timer.Elapsed += (s, e) => { timer.Stop(); RebuildPreview(); };
            Closing += (s, e) => { closing = true; ClearPreview(); };
            Closed += (s, e) => { RhinoDoc.CloseDocument -= OnCloseDocument; timer.Dispose(); };
            RhinoDoc.CloseDocument += OnCloseDocument;
            UpdateFields();
        }

        private bool SupportsSectionOffset => Kind == ProfileKind.Square || Kind == ProfileKind.Rectangle || Kind == ProfileKind.Lumber;
        private ProfileKind Kind => (ProfileKind)Math.Max(0, kind.SelectedIndex);
        private ProfileSettings Settings(out string inputError)
        {
            var stations = ParseStations(taperStations.Text, out inputError);
            return new ProfileSettings
            {
                Kind = Kind, Width = width.Value, Height = height.Value,
                Thickness = thickness.Value, Lip = lip.Value, Sides = (int)sides.Value,
                Placement = SupportsSectionOffset ? (SectionPlacement)Math.Max(0, placement.SelectedIndex) : SectionPlacement.Center,
                OffsetX = SupportsSectionOffset ? offsetX.Value : 0,
                OffsetY = SupportsSectionOffset ? offsetY.Value : 0,
                RotationDegrees = rotation.Value, CapEnds = cap.Checked == true,
                JoinMembers = join.Checked == true,
                StartScale = startScale.Value, EndScale = endScale.Value,
                IntermediateStations = stations,
                CustomOuterId = customOuterId, CustomInnerId = customInnerId,
                LumberSize = lumber.SelectedValue as string
            };
        }

        private static List<TaperStation> ParseStations(string input, out string error)
        {
            error = null;
            var stations = new List<TaperStation>();
            if (string.IsNullOrWhiteSpace(input)) return stations;
            foreach (var item in input.Split(','))
            {
                var pair = item.Trim().Split(':');
                if (pair.Length != 2 || !double.TryParse(pair[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double position)
                    || !double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double scale))
                {
                    error = "Enter taper stations as position:scale, separated by commas (example: 0.25:0.5, 0.5:1).";
                    return stations;
                }
                stations.Add(new TaperStation(position, scale));
            }
            return stations;
        }

        private void UpdateFields()
        {
            bool steel = Kind == ProfileKind.CStud || Kind == ProfileKind.IBeam || Kind == ProfileKind.Angle;
            bool round = Kind == ProfileKind.Circle || Kind == ProfileKind.Triangle || Kind == ProfileKind.Polygon;
            widthLabel.Text = round ? "Diameter" : "Width";
            customRow.Visible = Kind == ProfileKind.Custom;
            lumberRow.Visible = Kind == ProfileKind.Lumber;
            widthRow.Visible = Kind != ProfileKind.Lumber && Kind != ProfileKind.Custom;
            heightRow.Visible = Kind == ProfileKind.Rectangle || steel;
            thicknessRow.Visible = steel;
            lipRow.Visible = Kind == ProfileKind.CStud;
            sidesRow.Visible = Kind == ProfileKind.Polygon;
            rotationRow.Visible = Kind != ProfileKind.Circle;
            placementRow.Visible = offsetXRow.Visible = offsetYRow.Visible = SupportsSectionOffset;
            if (Kind == ProfileKind.Lumber) ApplyLumber();
            hint.Text = Kind == ProfileKind.Custom
                ? "Pick one closed planar profile, or outer and inner curves for a hollow section."
                : steel
                ? "Taper scales the whole section, including thickness."
                : SupportsSectionOffset
                ? "Inside/outside placement requires a closed border. Offsets use model units. Closed rails need matching end scales."
                : "Centered on the rail. Closed rails need matching end scales.";
            // Removing inactive rows also removes their spacing on Eto's Mac backend.
            settingsLayout.Items.Clear();
            foreach (var row in settingsRows)
                if (row.Visible) settingsLayout.Items.Add(row);
        }

        private void ApplyLumber()
        {
            if (Kind != ProfileKind.Lumber) return;
            double factor = Rhino.RhinoMath.UnitScale(UnitSystem.Inches, document.ModelUnitSystem);
            if (document.ModelUnitSystem == UnitSystem.None || document.ModelUnitSystem == UnitSystem.CustomUnits
                || double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0)
            {
                status.Text = "Set standard model units before choosing dimensional lumber.";
                return;
            }
            var dimensions = ProfileCatalog.GetLumberDimensions(lumber.SelectedValue as string ?? ProfileCatalog.LumberSizes[0]);
            updating = true;
            try { width.Value = dimensions[0] * factor; height.Value = dimensions[1] * factor; }
            finally { updating = false; }
        }

        private void QueuePreview()
        {
            if (updating || closing || picking || documentClosed) return;
            create.Enabled = false;
            timer.Stop(); timer.Start();
        }

        private void PickObjects(Action selectObjects)
        {
            if (picking || closing || cleared || documentClosed) return;
            picking = true;
            pickError = null;
            timer.Stop();
            create.Enabled = false;
            preview.Enabled = false;
            document.Views.Redraw();
            try
            {
                // PushPickButton temporarily releases the modal dialog to Rhino.
                // Keep preview work outside its callback, until the dialog is restored.
                this.PushPickButton((sender, args) => selectObjects());
            }
            catch (Exception ex) { pickError = "Selection failed: " + ex.Message; }
            finally
            {
                picking = false;
                if (!closing && !cleared && !documentClosed)
                {
                    RebuildPreview();
                    if (pickError != null) status.Text = pickError;
                }
            }
        }

        private void SelectRails()
        {
            if (closing || documentClosed) return;
            using (var getter = new GetObject())
            {
                getter.SetCommandPrompt("Select Pipe Studio path curves (maximum " + MaxBatchCurves + ")");
                getter.GeometryFilter = ObjectType.Curve;
                getter.SubObjectSelect = false;
                // Always enter interactive selection, even if curves are already selected.
                getter.EnablePreSelect(false, true);
                getter.AlreadySelectedObjectSelect = true;
                getter.GetMultiple(1, 0);
                if (closing || documentClosed || getter.CommandResult() != Rhino.Commands.Result.Success) return;
                if (getter.ObjectCount > MaxBatchCurves)
                {
                    pickError = "Select no more than " + MaxBatchCurves + " curves per batch. Previous paths retained.";
                    return;
                }
                rails.Clear();
                for (int i = 0; i < getter.ObjectCount; ++i) rails.Add(getter.Object(i).ObjectId);
            }
            railLabel.Text = rails.Count + " path curve(s) selected";
        }

        private void SelectCustomProfile()
        {
            if (closing || documentClosed) return;
            using (var getter = new GetObject())
            {
                getter.SetCommandPrompt("Select outer closed profile curve, optionally inner; press Enter after one");
                getter.GeometryFilter = ObjectType.Curve;
                getter.SubObjectSelect = false;
                getter.EnablePreSelect(false, true);
                getter.AlreadySelectedObjectSelect = true;
                getter.GetMultiple(1, 2);
                if (closing || documentClosed || getter.CommandResult() != Rhino.Commands.Result.Success) return;
                customOuterId = getter.Object(0).ObjectId;
                customInnerId = getter.ObjectCount == 2 ? getter.Object(1).ObjectId : Guid.Empty;
            }
            profileLabel.Text = customInnerId == Guid.Empty ? "One profile curve selected" : "Outer and inner profile curves selected";
        }

        private void RebuildPreview()
        {
            if (closing || cleared || picking || documentClosed) return;
            timer.Stop();
            preview.Clear();
            create.Enabled = false;
            if (Kind == ProfileKind.Lumber)
            {
                if (document.ModelUnitSystem == UnitSystem.None || document.ModelUnitSystem == UnitSystem.CustomUnits)
                {
                    status.Text = "Set standard model units before choosing dimensional lumber.";
                    return;
                }
                ApplyLumber();
            }
            var settings = Settings(out string inputError);
            if (inputError != null) { status.Text = inputError; return; }
            var error = settings.Validate();
            if (error != null) { status.Text = error; return; }
            if (rails.Count == 0) { status.Text = "Select curves to preview your members."; return; }
            try
            {
                int previewCount = Math.Min(rails.Count, PreviewCurves);
                var batch = GeometryEngine.Build(document,
                    rails.Count > PreviewCurves ? rails.GetRange(0, previewCount) : rails, settings);
                preview.Batch = batch;
                preview.Enabled = batch.Members.Count > 0;
                create.Enabled = batch.Members.Count > 0 || rails.Count > PreviewCurves;
                create.Text = rails.Count > PreviewCurves ? "Create up to " + rails.Count + " members"
                    : batch.Errors.Count == 0 ? "Create members" : "Create members (" + batch.Members.Count + ")";
                status.Text = rails.Count > PreviewCurves
                    ? "Previewing first " + previewCount + " of " + rails.Count + " curves. Create will process all."
                        + (batch.Errors.Count == 0 ? "" : " " + batch.Errors.Count + " preview issue(s): " + batch.Errors[0])
                    : batch.Members.Count + " member(s) ready."
                        + (batch.Errors.Count == 0 ? "" : " " + batch.Errors.Count + " issue(s). " + batch.Errors[0]);
                document.Views.Redraw();
            }
            catch (Exception ex) { preview.Clear(); status.Text = "Preview failed: " + ex.Message; }
        }

        private void CreateMembers()
        {
            if (picking || closing || cleared || documentClosed) return;
            RebuildPreview(); // Re-read the rails so creation never uses stale document geometry.
            var settings = Settings(out string inputError);
            if (inputError != null) { status.Text = inputError; return; }
            bool ownsBatch = rails.Count > PreviewCurves;
            var batch = ownsBatch ? GeometryEngine.Build(document, rails, settings) : preview.Batch;
            if (batch == null || batch.Members.Count == 0)
            {
                status.Text = batch != null && batch.Errors.Count > 0 ? batch.Errors[0] : "No valid members were produced.";
                if (ownsBatch) batch?.Dispose();
                return;
            }
            uint undo = document.BeginUndoRecord("Pipe Studio");
            var ids = new List<Guid>();
            try
            {
                foreach (var member in batch.Members)
                {
                    var attributes = new ObjectAttributes { Name = "Pipe Studio - " + ProfileCatalog.Names[(int)Kind], LayerIndex = document.Layers.CurrentLayerIndex };
                    attributes.SetUserString("PipeStudio.Profile", Kind.ToString());
                    if (member.RailId != Guid.Empty)
                        attributes.SetUserString("PipeStudio.Rail", member.RailId.ToString());
                    else
                        attributes.SetUserString("PipeStudio.Rails", string.Join(",", rails));
                    attributes.SetUserString("PipeStudio.JoinMembers", settings.JoinMembers.ToString());
                    attributes.SetUserString("PipeStudio.Placement", settings.Placement.ToString());
                    attributes.SetUserString("PipeStudio.OffsetX", settings.OffsetX.ToString(CultureInfo.InvariantCulture));
                    attributes.SetUserString("PipeStudio.OffsetY", settings.OffsetY.ToString(CultureInfo.InvariantCulture));
                    attributes.SetUserString("PipeStudio.StartScale", settings.StartScale.ToString(CultureInfo.InvariantCulture));
                    attributes.SetUserString("PipeStudio.EndScale", settings.EndScale.ToString(CultureInfo.InvariantCulture));
                    attributes.SetUserString("PipeStudio.TaperStations", taperStations.Text ?? "");
                    if (Kind == ProfileKind.Custom)
                    {
                        attributes.SetUserString("PipeStudio.CustomOuter", customOuterId.ToString());
                        if (customInnerId != Guid.Empty) attributes.SetUserString("PipeStudio.CustomInner", customInnerId.ToString());
                    }
                    foreach (var brep in member.Breps)
                    {
                        Guid id = document.Objects.AddBrep(brep, attributes);
                        if (id == Guid.Empty) throw new InvalidOperationException("Rhino could not add a member to the document.");
                        ids.Add(id);
                    }
                }
                if (batch.Errors.Count > 0)
                    foreach (string error in batch.Errors) RhinoApp.WriteLine("Pipe Studio: " + error);
                document.Objects.UnselectAll();
                foreach (var id in ids) document.Objects.Select(id);
                Created = true;
                RhinoApp.WriteLine("Pipe Studio created {0} member(s), {1} object(s); {2} issue(s) reported.", batch.Members.Count, ids.Count, batch.Errors.Count);
            }
            catch (Exception ex)
            {
                foreach (Guid id in ids) document.Objects.Delete(id, true);
                status.Text = "Creation failed: " + ex.Message;
            }
            finally
            {
                if (undo != 0) document.EndUndoRecord(undo);
                if (ownsBatch) batch.Dispose();
                document.Views.Redraw();
            }
            if (Created) Close();
        }

        private void OnCloseDocument(object sender, DocumentEventArgs e)
        {
            if (e.Document != document) return;
            documentClosed = true;
            if (!closing) Close();
        }

        internal void ClearPreview()
        {
            if (cleared) return;
            cleared = true;
            timer.Stop();
            RhinoDoc.CloseDocument -= OnCloseDocument;
            preview.Release();
        }
    }
}
