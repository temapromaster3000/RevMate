using Autodesk.Revit.DB;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// ElementId в long. В Revit 2024+ используется Value, в более старых — IntegerValue.
    /// </summary>
    internal static class RevitId
    {
        public static long ToLong(ElementId id)
        {
            if (id == null || id == ElementId.InvalidElementId)
            {
                return -1;
            }

#if REVIT2024_OR_GREATER
            return id.Value;
#else
            return id.IntegerValue;
#endif
        }

        public static ElementId FromInt(int id)
        {
            return FromLong(id);
        }

        public static ElementId FromLong(long id)
        {
#if REVIT2024_OR_GREATER
            return new ElementId(id);
#else
            return new ElementId(checked((int)id));
#endif
        }
    }
}
