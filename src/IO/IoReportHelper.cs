using Autodesk.DesignScript.Runtime;
using DynamoGIS.Data;
using DynamoServices;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace DynamoGIS.IO
{
    /// <summary>
    /// Shared helper for consistent IO overwrite validation, warning classification, and multi-return reports.
    /// </summary>
    [IsVisibleInDynamoLibrary(false)]
    internal static class IoReportHelper
    {
        internal static Dictionary<string, object> BuildReadResult(
            NtsLayer layer,
            int skippedCount,
            Dictionary<string, string> fieldMap,
            List<string> warnings,
            List<string> info)
        {
            var report = new Dictionary<string, object>
            {
                { "featureCount", layer.Count },
                { "skippedCount", skippedCount },
                { "crsSource", layer.CrsSource },
                { "fieldMap", fieldMap },
                { "warnings", warnings },
                { "info", info }
            };

            return new Dictionary<string, object>
            {
                { "layer", layer },
                { "report", report }
            };
        }

        internal static Dictionary<string, object> BuildWriteResult(
            List<string> files,
            Dictionary<string, string> fieldMap,
            List<string> warnings)
        {
            return new Dictionary<string, object>
            {
                { "success", true },
                { "files", files },
                { "fieldMap", fieldMap },
                { "warnings", warnings }
            };
        }

        internal static void EnsureCanOverwrite(IEnumerable<string> paths, bool overwrite)
        {
            if (overwrite) return;

            foreach (var path in paths)
            {
                if (File.Exists(path))
                {
                    throw new IOException(
                        $"Destination file already exists: '{path}'. Set 'overwrite' to true to replace existing files.");
                }
            }
        }

        internal static void RecordWarning(List<string> warnings, string message, bool alsoTrace = false)
        {
            warnings.Add(message);
            if (alsoTrace) Trace.TraceWarning(message);
            LogWarningMessageEvents.OnLogWarningMessage(message);
        }
    }
}
