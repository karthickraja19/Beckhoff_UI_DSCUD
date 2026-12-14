using System;
using System.Collections.Generic;
using System.Linq;

namespace Nova.Abstractions.Data.Models
{
    /// <summary>
    /// A named position of a gantry: a row of its recipe file ({Name}.xlsx or {Name}.csv in
    /// the data folder), with the move of each of its servos.
    /// </summary>
    public sealed class GantryPosition
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>The move per axis, keyed by the servo's EnumName. A servo without this position is absent.</summary>
        public Dictionary<string, GantryAxisMove> Axes { get; set; } = new Dictionary<string, GantryAxisMove>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>One servo's part of a gantry position.</summary>
    public sealed class GantryAxisMove
    {
        public double Value { get; set; }
        public double Speed { get; set; }
        public double Acceleration { get; set; }
        public double Deceleration { get; set; }
    }

    /// <summary>The column keys of the Gantry tab's table, as V3 names them: one group of four per servo.</summary>
    public static class GantryRecipeColumns
    {
        public const string Position = "Position";

        public static string Value(string servo) => servo + "_Value";
        public static string Speed(string servo) => servo + "_Speed";
        public static string Acc(string servo) => servo + "_Acc";
        public static string Dec(string servo) => servo + "_Dec";
    }

    /// <summary>One axis of a gantry module (Gantry.json).</summary>
    public sealed class GantryAxisDefinition
    {
        /// <summary>The servo's EnumName, which is also its axis ComponentId.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>"X", "Y", "Z" or "R" (Gantry.json); blank when Gantry.json does not give one.</summary>
        public string Type { get; set; } = string.Empty;

        public int MovementPriority { get; set; }
        public int SafePositionPriority { get; set; }
    }

    public sealed class RobotPointRecord
    {
        public string PointName { get; set; } = string.Empty;
        public string Value { get; set; } = "0";
    }

    /// <summary>
    /// One CNC channel of the Recipe page's CNC tab (Data\CncRecipe.json): which servo
    /// drives each of its axes, and its named positions, each taught on every axis.
    /// </summary>
    public sealed class CncChannelRecipe
    {
        /// <summary>
        /// The channel's axes, in the PLC's order: X1, Y1, Z1 linear, B, C rotational, then
        /// the second linear pair X2, Z2.
        /// </summary>
        public static readonly IReadOnlyList<string> AxisNames = new[] { "X1", "Y1", "Z1", "B", "C", "X2", "Z2" };

        /// <summary>The axes of the Jog &amp; Teach recipe table.</summary>
        public static readonly IReadOnlyList<string> TeachAxisNames = new[] { "X1", "Y1", "Z1", "B", "C" };

        /// <summary>The axes of the Pre-Inspection and Post-Inspection tables.</summary>
        public static readonly IReadOnlyList<string> InspectionAxisNames = new[] { "X2", "Z2" };

        /// <summary>True for B and C (degrees); every other axis is linear (mm).</summary>
        public static bool IsRotational(string axis) => axis == "B" || axis == "C";

        // B and C were called A and R until 2026-12-13, and files saved on a machine before
        // then (CncRecipe.csv / .json, PlcSymbols.json, FiveAxisSettings.json) still say so.

        /// <summary>
        /// An axis or axis column name as it is called now: "A" gives "B", "R_Speed" gives
        /// "C_Speed". Every other name is returned unchanged.
        /// </summary>
        public static string CurrentName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return name;

            int cut = name.IndexOf('_');
            string axis = cut < 0 ? name : name.Substring(0, cut);
            string rest = cut < 0 ? string.Empty : name.Substring(cut);

            if (string.Equals(axis, "A", StringComparison.OrdinalIgnoreCase))
                return "B" + rest;
            if (string.Equals(axis, "R", StringComparison.OrdinalIgnoreCase))
                return "C" + rest;
            return name;
        }

        /// <summary>A CNC axis's servo id as it is called now ("CNC1_A" gives "CNC1_B"); any other servo name is unchanged.</summary>
        public static string CurrentServoName(string servo)
        {
            int cut = servo == null ? -1 : servo.IndexOf('_');
            if (cut < 0 || !servo.StartsWith("CNC", StringComparison.OrdinalIgnoreCase))
                return servo;

            return servo.Substring(0, cut + 1) + CurrentName(servo.Substring(cut + 1));
        }

        // An axis's four columns, in the recipe table and in CncRecipe.csv. The position's is
        // the axis name itself.
        public static string SpeedColumn(string axis) => axis + "_Speed";
        public static string AccelerationColumn(string axis) => axis + "_Acc";
        public static string DecelerationColumn(string axis) => axis + "_Dec";

        /// <summary>Every value column: position, speed, acceleration, deceleration of each axis in <see cref="AxisNames"/> order.</summary>
        public static IEnumerable<string> ValueColumns() => ValueColumns(AxisNames);

        /// <summary>The same for the axes given.</summary>
        public static IEnumerable<string> ValueColumns(IEnumerable<string> axes) => axes.SelectMany(axis =>
            new[] { axis, SpeedColumn(axis), AccelerationColumn(axis), DecelerationColumn(axis) });

        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The PLC's CNC recipe (1-based) this channel's positions are written to; 0 when the
        /// channel is not mapped to one, and its positions are not written to the PLC.
        /// </summary>
        public int PlcChannel { get; set; }

        public List<CncAxisRecipe> Axes { get; set; } = new List<CncAxisRecipe>();

        /// <summary>The channel's positions, in the order the PLC numbers them (row 1 first).</summary>
        public List<CncPositionRecipe> Positions { get; set; } = new List<CncPositionRecipe>();
    }

    /// <summary>The Setting page's CNC tabs that teach their own X2 / Z2 positions.</summary>
    public enum CncInspectionStage
    {
        PreInspection = 0,
        PostInspection = 1,
    }

    public sealed class CncAxisRecipe
    {
        /// <summary>One of <see cref="CncChannelRecipe.AxisNames"/>.</summary>
        public string Axis { get; set; } = string.Empty;

        /// <summary>The servo's EnumName in Data\Servos.json; blank when the axis is not mapped.</summary>
        public string Servo { get; set; } = string.Empty;
    }

    /// <summary>A named position of a CNC channel: its name is kept from the JSON, its values taught or typed.</summary>
    public sealed class CncPositionRecipe
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>The taught position per axis name: mm, degrees for B and C. An axis left out is 0.</summary>
        public Dictionary<string, double> Values { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The speed, acceleration and deceleration per axis name. An axis left out has all three 0 (not set).</summary>
        public Dictionary<string, CncAxisMotion> Motion { get; set; } = new Dictionary<string, CncAxisMotion>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>How one axis goes to a CNC position; 0 = not set.</summary>
    public sealed class CncAxisMotion
    {
        public double Speed { get; set; }

        public double Acceleration { get; set; }

        public double Deceleration { get; set; }
    }

    /// <summary>A gantry module of Gantry.json: its axes, and the PLC gantry its recipe goes to.</summary>
    public sealed class GantryModuleDefinition
    {
        public string ModuleName { get; set; } = string.Empty;

        /// <summary>
        /// The gantry's axes: the servos its recipe file's column groups name, in that order,
        /// which is the PLC's axis number (E_Servo) 1, 2, ... Type and priorities come from
        /// Gantry.json's Axes where it lists the servo; otherwise Type is blank (no jog button).
        /// </summary>
        public IReadOnlyList<GantryAxisDefinition> Axes { get; set; } = Array.Empty<GantryAxisDefinition>();

        /// <summary>The axes' names in the order they move to a position (MovementPriority; 0 last).</summary>
        public IReadOnlyList<string> MovementPriority { get; set; } = Array.Empty<string>();

        /// <summary>The same for a position whose name contains "safe" (SafePositionPriority).</summary>
        public IReadOnlyList<string> SafePositionPriority { get; set; } = Array.Empty<string>();

        /// <summary>
        /// The PLC gantry (E_Recipe, 1-based) whose recipe this module's table is written to;
        /// 0 when the module is not mapped to one, and its recipe is not written to the PLC.
        /// </summary>
        public int PlcGantry { get; set; }
    }

    public enum RecipeSaveStatus
    {
        Saved = 0,
        NoChanges = 1,
    }

    public sealed class RecipeSaveResult
    {
        public RecipeSaveStatus Status { get; }
        public string Message { get; }

        public bool IsSaved => Status == RecipeSaveStatus.Saved;
        public bool IsNoChanges => Status == RecipeSaveStatus.NoChanges;

        private RecipeSaveResult(RecipeSaveStatus status, string message)
        {
            Status = status;
            Message = message;
        }

        public static RecipeSaveResult Saved(string message)
        {
            return new RecipeSaveResult(RecipeSaveStatus.Saved, message);
        }

        public static RecipeSaveResult NoChanges(string message)
        {
            return new RecipeSaveResult(RecipeSaveStatus.NoChanges, message);
        }
    }
}
