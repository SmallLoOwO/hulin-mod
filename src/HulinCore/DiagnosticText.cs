using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace HulinLab
{
    public static class DiagnosticText
    {
        // Metadata only. Never interpolate messages, source locations, parameter values or endpoints.
        public static string Symbol(string value) =>
            value != null && Regex.IsMatch(value, @"\A[A-Za-z_][A-Za-z0-9_.+<>\x60-]{0,150}\z")
            && !Regex.IsMatch(value, @"\d{7}|\d+\.\d+\.\d+\.\d+") ? value : "unknown";

        public static string Error(Exception error)
        {
            var frames = new StackTrace(error, false).GetFrames() ?? Array.Empty<StackFrame>();
            var stack = frames.Select(f => f.GetMethod()).Where(m => m != null)
                .Select(m => Symbol(m.DeclaringType?.FullName) + "." + Symbol(m.Name));
            return Symbol(error.GetType().Name) + " " + string.Join(" <- ", stack)
                + (error.InnerException == null ? "" : " cause " + Error(error.InnerException));
        }
    }
}
