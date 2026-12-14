using System;

namespace PipeStudio
{
    internal sealed class GeometryIssue
    {
        public Guid RailId;
        public int RailIndex = -1;
        public string Message;
        public bool IsJoin;
        public string Summary => IsJoin ? "Join: " + Message
            : RailIndex >= 0 ? "Rail " + (RailIndex + 1) + ": " + Message : Message;
        public override string ToString() => Summary;
    }
}
