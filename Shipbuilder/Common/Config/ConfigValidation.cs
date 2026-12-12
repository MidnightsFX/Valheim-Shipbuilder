using System.Collections.Generic;

#pragma warning disable IDE0130
namespace Shipbuilder {
#pragma warning restore IDE0130

    // What a config file's Validate hook hands back.
    //
    // Warnings and errors are two lists rather than one list with a severity field, because the split is
    // what decides whether the file is used at all. "This prefab name does not resolve" is a warning --
    // the rest of the file is perfectly usable and the admin needs to know about the one bad line.
    // "This file has no entries" is an error -- nothing downstream can work, so the file's
    // ConfigFailurePolicy takes over. Only errors route to the policy; warnings are logged and dropped.
    internal class ValidationReport {
        internal readonly List<string> Warnings = new List<string>();
        internal readonly List<string> Errors = new List<string>();

        internal bool HasErrors {
            get { return Errors.Count > 0; }
        }

        internal ValidationReport Warn(string message) {
            Warnings.Add(message);
            return this;
        }

        internal ValidationReport Error(string message) {
            Errors.Add(message);
            return this;
        }
    }
}
