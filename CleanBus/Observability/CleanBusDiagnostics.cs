using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace CleanBusMediator.Observability
{
    /// <summary>
    /// Central observability hub for CleanBusMediator.
    /// Exposes an <see cref="ActivitySource"/> for distributed tracing (OpenTelemetry-compatible)
    /// and a <see cref="Meter"/> for metrics — both built into .NET 6+ with zero extra dependencies.
    ///
    /// <para>To enable tracing with OpenTelemetry, add the source in your setup:
    /// <code>
    /// builder.Services.AddOpenTelemetry()
    ///     .WithTracing(t => t.AddSource(CleanBusDiagnostics.SourceName));
    /// </code>
    /// </para>
    /// <para>To enable metrics with OpenTelemetry:
    /// <code>
    /// builder.Services.AddOpenTelemetry()
    ///     .WithMetrics(m => m.AddMeter(CleanBusDiagnostics.MeterName));
    /// </code>
    /// </para>
    /// </summary>
    public static class CleanBusDiagnostics
    {
        /// <summary>The ActivitySource name to subscribe to for distributed tracing.</summary>
        public const string SourceName = "CleanBusMediator";

        /// <summary>The Meter name to subscribe to for metrics.</summary>
        public const string MeterName = "CleanBusMediator";

        /// <summary>Library version used in ActivitySource and Meter registration.</summary>
        public const string Version = "1.1.0";

        private static readonly ActivitySource _activitySource = new(SourceName, Version);
        private static readonly Meter _meter = new(MeterName, Version);

        // --- Metrics instruments ---

        /// <summary>Counts total commands dispatched via Send().</summary>
        public static readonly Counter<long> CommandsSent =
            _meter.CreateCounter<long>("cleanbus.commands.sent", description: "Total commands dispatched via Send.");

        /// <summary>Counts total events published via Publish().</summary>
        public static readonly Counter<long> EventsPublished =
            _meter.CreateCounter<long>("cleanbus.events.published", description: "Total events dispatched via Publish.");

        /// <summary>Counts total stream commands dispatched via Stream().</summary>
        public static readonly Counter<long> StreamsStarted =
            _meter.CreateCounter<long>("cleanbus.streams.started", description: "Total stream commands started via Stream.");

        /// <summary>Measures command handler execution duration in milliseconds.</summary>
        public static readonly Histogram<double> CommandDuration =
            _meter.CreateHistogram<double>("cleanbus.command.duration", unit: "ms", description: "Command handler execution duration.");

        // --- ActivitySource helpers ---

        internal static Activity? StartSendActivity(Type commandType)
        {
            var activity = _activitySource.StartActivity(
                $"Send {commandType.Name}",
                ActivityKind.Internal);

            activity?.SetTag("cleanbus.command.type", commandType.FullName);
            return activity;
        }

        internal static Activity? StartPublishActivity(Type eventType)
        {
            var activity = _activitySource.StartActivity(
                $"Publish {eventType.Name}",
                ActivityKind.Internal);

            activity?.SetTag("cleanbus.event.type", eventType.FullName);
            return activity;
        }

        internal static Activity? StartStreamActivity(Type commandType)
        {
            var activity = _activitySource.StartActivity(
                $"Stream {commandType.Name}",
                ActivityKind.Internal);

            activity?.SetTag("cleanbus.stream.type", commandType.FullName);
            return activity;
        }
    }
}
