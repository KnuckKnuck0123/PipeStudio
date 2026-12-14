using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Rhino;
using Rhino.PlugIns;

namespace PipeStudio
{
    /// <summary>Versioned, document-independent setup. Source object IDs are never remembered.</summary>
    internal static class StudioSettingsStore
    {
        private const string Key = "LastSetup.v1";
        private static Dictionary<string, string> session;
        internal sealed class Setup
        {
            internal ProfileSettings Settings = new ProfileSettings();
            internal bool Shaded = true;
            internal bool Edges;
        }

        internal static Dictionary<string, string> Metadata(ProfileSettings settings, UnitSystem units)
        {
            var result = new Dictionary<string, string> {
                ["SettingsVersion"] = "1", ["Profile"] = settings.Kind.ToString(),
                ["Units"] = units.ToString(), ["UnitsCode"] = ((int)units).ToString(CultureInfo.InvariantCulture),
                ["Width"] = Number(settings.Width), ["Height"] = Number(settings.Height),
                ["Thickness"] = Number(settings.Thickness), ["Lip"] = Number(settings.Lip),
                ["Sides"] = settings.Sides.ToString(CultureInfo.InvariantCulture),
                ["RotationDegrees"] = Number(settings.RotationDegrees),
                ["Placement"] = settings.Placement.ToString(),
                ["OffsetX"] = Number(settings.OffsetX), ["OffsetY"] = Number(settings.OffsetY),
                ["StartScale"] = Number(settings.StartScale), ["EndScale"] = Number(settings.EndScale),
                ["CapEnds"] = settings.CapEnds.ToString(), ["JoinMembers"] = settings.JoinMembers.ToString(),
                ["LumberSize"] = settings.LumberSize ?? "2x4",
                ["TaperStations"] = string.Join(",", settings.IntermediateStations.Select(
                    station => Number(station.Position) + ":" + Number(station.Scale)))
            };
            return result;
        }

        internal static Setup Load(UnitSystem targetUnits)
        {
            var defaults = new Setup();
            try
            {
                var data = session;
                if (data == null)
                {
                    var plugin = PlugIn.Find(typeof(StudioSettingsStore).Assembly);
                    var lines = plugin?.Settings.GetStringList(Key, new string[0]);
                    if (lines == null || lines.Length == 0) return defaults;
                    data = new Dictionary<string, string>();
                    foreach (var line in lines)
                    {
                        int separator = line.IndexOf('=');
                        if (separator > 0) data[line.Substring(0, separator)] = line.Substring(separator + 1);
                    }
                }
                if (Read(data, "SettingsVersion", "") != "1") return defaults;
                var settings = new ProfileSettings {
                    Kind = (ProfileKind)Enum.Parse(typeof(ProfileKind), Read(data, "Profile", "Circle")),
                    Width = ReadNumber(data, "Width", 2), Height = ReadNumber(data, "Height", 4),
                    Thickness = ReadNumber(data, "Thickness", .125), Lip = ReadNumber(data, "Lip", .5),
                    Sides = int.Parse(Read(data, "Sides", "6"), CultureInfo.InvariantCulture),
                    RotationDegrees = ReadNumber(data, "RotationDegrees", 0),
                    Placement = (SectionPlacement)Enum.Parse(typeof(SectionPlacement), Read(data, "Placement", "Center")),
                    OffsetX = ReadNumber(data, "OffsetX", 0), OffsetY = ReadNumber(data, "OffsetY", 0),
                    StartScale = ReadNumber(data, "StartScale", 1), EndScale = ReadNumber(data, "EndScale", 1),
                    CapEnds = ReadBool(data, "CapEnds", true), JoinMembers = ReadBool(data, "JoinMembers", false),
                    LumberSize = Read(data, "LumberSize", "2x4")
                };
                foreach (var entry in Read(data, "TaperStations", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var pair = entry.Split(':');
                    if (pair.Length != 2) return defaults;
                    settings.IntermediateStations.Add(new TaperStation(double.Parse(pair[0], CultureInfo.InvariantCulture),
                        double.Parse(pair[1], CultureInfo.InvariantCulture)));
                }
                var savedUnits = (UnitSystem)int.Parse(Read(data, "UnitsCode", ((int)targetUnits).ToString()), CultureInfo.InvariantCulture);
                if (savedUnits != targetUnits)
                {
                    if (savedUnits == UnitSystem.None || savedUnits == UnitSystem.CustomUnits ||
                        targetUnits == UnitSystem.None || targetUnits == UnitSystem.CustomUnits) return defaults;
                    double factor = RhinoMath.UnitScale(savedUnits, targetUnits);
                    if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0) return defaults;
                    settings.Width *= factor; settings.Height *= factor; settings.Thickness *= factor;
                    settings.Lip *= factor; settings.OffsetX *= factor; settings.OffsetY *= factor;
                }
                if (!Valid(settings) || settings.Width > 1000000 || settings.Height > 1000000 ||
                    settings.Thickness > 1000000 || settings.Lip > 1000000 ||
                    Math.Abs(settings.OffsetX) > 1000000 || Math.Abs(settings.OffsetY) > 1000000 ||
                    settings.StartScale < .01 || settings.StartScale > 100 ||
                    settings.EndScale < .01 || settings.EndScale > 100) return defaults;
                return new Setup { Settings = settings, Shaded = ReadBool(data, "Shaded", true), Edges = ReadBool(data, "Edges", false) };
            }
            catch { return defaults; } // Corrupt or older preferences must never prevent opening the panel.
        }

        internal static void Save(ProfileSettings settings, UnitSystem units, bool shaded, bool edges)
        {
            if (!Valid(settings)) return;
            session = Metadata(settings, units);
            session["Shaded"] = shaded.ToString();
            session["Edges"] = edges.ToString();
            try
            {
                var plugin = PlugIn.Find(typeof(StudioSettingsStore).Assembly);
                if (plugin == null) return; // Reflection-only validation still has an isolated session cache.
                plugin.Settings.SetStringList(Key, session.Select(pair => pair.Key + "=" + pair.Value).ToArray());
                plugin.SaveSettings();
            }
            catch (Exception ex) { RhinoApp.WriteLine("Pipe Studio: could not remember this setup: " + ex.Message); }
        }

        private static bool Valid(ProfileSettings settings)
        {
            var copy = settings.Clone();
            // A remembered custom setup deliberately has no source IDs; it asks for new profile curves.
            if (copy.Kind == ProfileKind.Custom && copy.CustomOuterId == Guid.Empty)
                copy.CustomOuterId = new Guid("b67bc967-9957-49b3-9fc0-1fa98448084f");
            return copy.Validate() == null;
        }
        private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        private static string Read(Dictionary<string, string> data, string key, string fallback)
            => data.TryGetValue(key, out string value) ? value : fallback;
        private static double ReadNumber(Dictionary<string, string> data, string key, double fallback)
            => double.Parse(Read(data, key, Number(fallback)), CultureInfo.InvariantCulture);
        private static bool ReadBool(Dictionary<string, string> data, string key, bool fallback)
            => bool.Parse(Read(data, key, fallback.ToString()));
    }
}
