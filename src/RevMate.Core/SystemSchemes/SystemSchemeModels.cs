using System.Collections.Generic;

namespace RevMate.Core.SystemSchemes
{
    public sealed class MepSystemInfo
    {
        public long Id { get; set; }

        public string Name { get; set; }

        public string TypeName { get; set; }

        public string Kind { get; set; }

        public int ElementCount { get; set; }

        public bool HasScheme { get; set; }
    }

    public sealed class View3DInfo
    {
        public long Id { get; set; }

        public string Name { get; set; }
    }

    public enum ParameterState
    {
        WillCreate,
        Exists,
        Conflict
    }

    public sealed class ParameterStatusInfo
    {
        public ParameterState State { get; set; }

        public string Message { get; set; }

        public bool IsConflict
        {
            get { return State == ParameterState.Conflict; }
        }
    }

    public sealed class SystemSchemeOptions
    {
        public SystemSchemeOptions()
        {
            SelectedSystemIds = new List<long>();
            Groups = new List<SystemSchemeGroupOptions>();
        }

        public List<long> SelectedSystemIds { get; set; }

        public List<SystemSchemeGroupOptions> Groups { get; set; }

        public bool IsCombined { get; set; }

        public string CombinedName { get; set; }

        public string Prefix { get; set; }

        public long BaseViewId { get; set; }

        public bool LockViews { get; set; }
    }

    public sealed class SystemSchemeGroupOptions
    {
        public SystemSchemeGroupOptions()
        {
            SystemIds = new List<long>();
        }

        public string ViewName { get; set; }

        public List<long> SystemIds { get; set; }
    }

    public sealed class SystemSchemeReport
    {
        public SystemSchemeReport()
        {
            CreatedViewNames = new List<string>();
            SkippedViewNames = new List<string>();
            Warnings = new List<string>();
        }

        public string ParameterName { get; set; }

        public bool ParameterCreated { get; set; }

        public int UpdatedElementCount { get; set; }

        public int CreatedFilterCount { get; set; }

        public long FirstCreatedViewId { get; set; }

        public List<string> CreatedViewNames { get; private set; }

        public List<string> SkippedViewNames { get; private set; }

        public List<string> Warnings { get; private set; }
    }
}
