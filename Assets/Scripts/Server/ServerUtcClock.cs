using System;
using System.Collections.Generic;

namespace Muks.BackEnd
{
    /// <summary>Main-thread server samples. Explicit queries always require a live response, never a cache hit.</summary>
    public sealed class ServerUtcClock
    {
        private const double RefreshSeconds = 60, RetrySeconds = 10, TimeoutSeconds = 10;
        private readonly Func<double> _seconds;
        private readonly Action<Action<DateTime>, Action<BackendState>, Func<bool>> _send;
        private readonly Action<DateTime> _record;
        private DateTime _utc;
        private double _anchor, _retryAt, _last;
        private Request _pending;
        public bool Pending => _pending != null;

        private sealed class Request
        {
            public double Deadline;
            public bool Background;
            public readonly List<(Action<DateTime> success, Action<BackendState> fail, Func<bool> current)> Waiters =
                new List<(Action<DateTime>, Action<BackendState>, Func<bool>)>();

            public bool Needed()
            {
                if (Background) return true;
                foreach (var waiter in Waiters)
                    if (waiter.current == null || waiter.current()) return true;
                return false;
            }
        }

        public ServerUtcClock(Func<double> seconds, Action<Action<DateTime>, Action<BackendState>, Func<bool>> send,
            Action<DateTime> record)
        {
            _seconds = seconds ?? throw new ArgumentNullException(nameof(seconds));
            _send = send ?? throw new ArgumentNullException(nameof(send));
            _record = record ?? throw new ArgumentNullException(nameof(record));
        }

        public static DateTime KoreaTime(DateTime utc)
        {
            if (utc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(utc));
            return DateTime.SpecifyKind(utc.AddHours(9), DateTimeKind.Unspecified);
        }

        private double Now()
        {
            double now = _seconds();
            // A timer discontinuity must never move an established game day backwards.
            if (now > _last && !double.IsInfinity(now)) _last = now;
            return _last;
        }

        public bool TryRead(out DateTime utc)
        {
            Poll();
            double now = Now();
            if ((_utc == default || now - _anchor >= RefreshSeconds) && now >= _retryAt)
            {
                if (_pending != null) _pending.Background = true;
                else Start(new Request { Background = true }, now);
            }
            utc = _utc == default ? default : _utc.AddSeconds(Now() - _anchor);
            return utc != default;
        }

        public void Query(Action<DateTime> success, Action<BackendState> fail, Func<bool> current)
        {
            Poll();
            if (current != null && !current()) return;
            double now = Now();
            if (now < _retryAt) { fail?.Invoke(BackendState.Failure); return; }
            var request = _pending ?? new Request();
            request.Waiters.Add((success, fail, current));
            if (_pending == null) Start(request, now);
        }

        private void Start(Request request, double now)
        {
            _pending = request;
            request.Deadline = now + TimeoutSeconds;
            bool Current() => _pending == request && Now() < request.Deadline && request.Needed();
            try
            {
                _send(utc => { if (Current()) Finish(request, utc, BackendState.Failure); },
                    state => { if (Current()) Finish(request, default, state); }, Current);
            }
            catch (Exception) when (_pending == request)
            {
                Finish(request, default, BackendState.Failure);
            }
        }

        public void Poll()
        {
            var request = _pending;
            if (request == null) return;
            if (!request.Needed()) _pending = null;
            else if (Now() >= request.Deadline) Finish(request, default, BackendState.Failure);
        }

        public void Cancel() => _pending = null;

        private void Finish(Request request, DateTime utc, BackendState failure)
        {
            _pending = null;
            double now = Now();
            bool valid = utc.Kind == DateTimeKind.Utc && utc.Year > 1 && utc.Year < 9999;
            if (valid)
            {
                DateTime prior = _utc == default ? default : _utc.AddSeconds(now - _anchor);
                _utc = utc < prior ? prior : utc;
                _anchor = now;
                _record(utc);
            }
            else _retryAt = now + RetrySeconds;

            Exception first = null;
            foreach (var waiter in request.Waiters)
            {
                try
                {
                    if (waiter.current != null && !waiter.current()) continue;
                    if (valid) waiter.success?.Invoke(utc);
                    else waiter.fail?.Invoke(failure);
                }
                catch (Exception ex) { first = first ?? ex; }
            }
            if (first != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
        }
    }
}
