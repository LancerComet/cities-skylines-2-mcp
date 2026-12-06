using System;
using System.Collections.Generic;

namespace CS2MCP
{
    public static class GridPlanValidationTests
    {
        public static int Run()
        {
            int checks = 0;
            Action<bool, string> check = (condition, message) =>
            {
                if (!condition) throw new Exception(message);
                checks++;
            };
            List<float> parsed;
            check(GridPlanValidation.TryFloatList("0, 8;16", out parsed) && parsed.Count == 3, "valid list");
            check(!GridPlanValidation.TryFloatList("NaN", out parsed), "reject NaN");
            check(!GridPlanValidation.TryFloatList("Infinity", out parsed), "reject Infinity");
            check(!GridPlanValidation.TryFloatList("bad", out parsed), "reject malformed coordinates");
            var axis = GridPlanValidation.Axis(0, 80, 40);
            check(axis.Count == 3 && axis[0] == 0 && axis[2] == 80, "normal axis and inclusive endpoint");
            axis = GridPlanValidation.Axis(0, 85, 40);
            check(axis.Count == 3 && axis[2] == 80, "no coordinate outside bounds");
            check(GridPlanValidation.Axis(0, float.MaxValue, 8).Count == 201, "bounded allocation");
            check(GridPlanValidation.Axis(1e20f, 2e20f, 8).Count == 201, "large floats cannot stall the loop");
            check(GridPlanValidation.Axis(0, float.PositiveInfinity, 8).Count == 0, "reject infinite bounds");
            check(GridPlanValidation.Axis(0, 80, float.NaN).Count == 0, "reject NaN step");
            check(GridPlanValidation.Axis(0, 80, 0).Count == 0, "reject zero step");
            check(GridPlanValidation.Axis(80, 0, 8).Count == 0, "reject reversed bounds");
            return checks;
        }
    }
}
