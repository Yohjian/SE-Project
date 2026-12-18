using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using QuattroLingo.Helpers;

namespace QuattroLingo.Tests.Helpers
{
    internal sealed class MetricRecorder : IDisposable
    {
        private readonly MeterListener _listener = new();
        private readonly AsyncLocal<bool> _isRecording = new();

        private readonly ConcurrentDictionary<string, long> _measurements =
            new();

        public MetricRecorder()
        {
            _isRecording.Value = true;

            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == GameMetrics.MeterName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };

            _listener.SetMeasurementEventCallback<long>(
                (instrument, measurement, tags, state) =>
                {
                    if (_isRecording.Value)
                    {
                        _measurements.AddOrUpdate(
                            instrument.Name,
                            measurement,
                            (_, current) => current + measurement);
                    }
                });

            _listener.Start();
        }

        public long GetCount(string metricName)
        {
            return _measurements.TryGetValue(metricName, out var value)
                ? value
                : 0;
        }

        public void Dispose()
        {
            _isRecording.Value = false;
            _listener.Dispose();
        }
    }
}