#pragma warning disable IDE0130
namespace Shipbuilder {
#pragma warning restore IDE0130

    internal static class TerminalArgs {
        internal static string GetString(this string[] args, int index, string fallback = "") {
            if (args == null || args.Length <= index) { return fallback; }
            return args[index];
        }
    }
}
