using NLog;
using NLog.Config;
using NLog.Layouts;
using NLog.Targets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Teal.Library.Log
{
    /// <summary>
    /// A custom log without the model type, so code that only holds "some custom log" (the PLC
    /// bridge) can hand it an object. Use <see cref="CustomLog{T}"/> to write one.
    /// </summary>
    public interface ICustomLog
    {
        /// <summary>The NLog logger name the log was created with.</summary>
        string Name { get; }

        /// <summary>The model class or struct one row is written from.</summary>
        Type ModelType { get; }

        /// <summary>The CSV columns after Date_Time, one per model member, in the model's order.</summary>
        IReadOnlyList<string> Columns { get; }

        /// <summary>False when the NLog target could not be found or the model has no members: nothing is written.</summary>
        bool IsReady { get; }

        /// <summary>Writes one row from a model object of type <see cref="ModelType"/>. False if it could not be written.</summary>
        bool LogModel(object model);
    }

    /// <summary>
    /// One custom log for one kind of data: pass the whole model, one row is written.
    /// <code>
    /// static readonly CustomLog&lt;ProductionLogModel&gt; ProductionLog =
    ///     new CustomLog&lt;ProductionLogModel&gt;("ProductionLogger", "ProductionTarget");
    ///
    /// ProductionLog.Log(model);
    /// </code>
    /// The CSV columns are the model's public properties - or, when it has none, its public
    /// fields - in declaration order. The NLog file target named <c>targetName</c> must already
    /// exist in NLog.config (with a rule for <c>loggerName</c> that writes to it). A Date_Time
    /// column is added in front automatically. A new kind of data is a new model class and one
    /// more <c>CustomLog&lt;T&gt;</c>; nothing here changes.
    /// </summary>
    public sealed class CustomLog<T> : ICustomLog
    {
        private readonly NLog.Logger _logger;   // NLog's logger, NOT Teal.Library.Log.Logger
        private readonly string[] _headers;
        private readonly Func<object, object>[] _getters;

        /// <param name="loggerName">The NLog logger name; the rule in NLog.config names it.</param>
        /// <param name="targetName">The NLog file target the rows go to.</param>
        public CustomLog(string loggerName, string targetName)
        {
            Name = loggerName;
            _headers = new string[0];
            _getters = new Func<object, object>[0];

            try
            {
                if (string.IsNullOrWhiteSpace(loggerName))
                    throw new ArgumentException("Logger name cannot be empty.");

                if (string.IsNullOrWhiteSpace(targetName))
                    throw new ArgumentException("Target name cannot be empty.");

                List<MemberInfo> members = Discover(typeof(T));
                if (members.Count == 0)
                    throw new InvalidOperationException(
                        typeof(T).Name + " has no public properties or fields to write as columns.");

                LoggingConfiguration config = LogManager.Configuration;
                if (config == null)
                    throw new InvalidOperationException("NLog configuration not loaded.");

                FileTarget target = config.FindTargetByName(targetName) as FileTarget;
                if (target == null)
                    throw new InvalidOperationException(
                        "File target '" + targetName + "' was not found in NLog.config.");

                string[] headers = members.Select(m => m.Name).ToArray();

                target.Layout = BuildCsvLayout(headers);
                LogManager.ReconfigExistingLoggers();

                // Set only after everything succeeded, so IsReady is reliable.
                _headers = headers;
                _getters = members.Select(Getter).ToArray();
                _logger = LogManager.GetLogger(loggerName);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Custom Log", loggerName ?? string.Empty, ex.Message, "");
            }
        }

        public string Name { get; }

        public Type ModelType => typeof(T);

        public IReadOnlyList<string> Columns => _headers;

        public bool IsReady => _logger != null;

        /// <summary>Writes one row: Date_Time, then the model's values. False if it could not be written.</summary>
        public bool Log(T model)
        {
            object boxed = model;
            if (boxed == null || !IsReady)
                return false;

            try
            {
                LogEventInfo logEvent = new LogEventInfo(LogLevel.Info, _logger.Name, string.Empty);
                for (int i = 0; i < _getters.Length; i++)
                    logEvent.Properties[_headers[i]] = _getters[i](boxed);

                _logger.Log(logEvent);
                return true;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Custom Log", Name, ex.Message, ex.StackTrace);
                return false;
            }
        }

        bool ICustomLog.LogModel(object model)
        {
            return model is T typed && Log(typed);
        }

        private static CsvLayout BuildCsvLayout(string[] headers)
        {
            CsvLayout layout = new CsvLayout
            {
                Delimiter = CsvColumnDelimiterMode.Comma,
                WithHeader = true
            };

            layout.Columns.Add(new CsvColumn("Date_Time", "${date:format=dd-MM-yyyy HH\\:mm\\:ss}"));

            foreach (string header in headers)
                layout.Columns.Add(new CsvColumn(header, "${event-properties:" + header + "}"));

            return layout;
        }

        private static List<MemberInfo> Discover(Type type)
        {
            List<MemberInfo> members = new List<MemberInfo>();
            members.AddRange(type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .OrderBy(p => p.MetadataToken));

            if (members.Count == 0)
            {
                members.AddRange(type.GetFields(BindingFlags.Public | BindingFlags.Instance)
                    .OrderBy(f => f.MetadataToken));
            }

            return members;
        }

        private static Func<object, object> Getter(MemberInfo member)
        {
            PropertyInfo property = member as PropertyInfo;
            if (property != null)
                return instance => property.GetValue(instance, null);

            FieldInfo field = (FieldInfo)member;
            return instance => field.GetValue(instance);
        }
    }
}
