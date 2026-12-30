using System;
using System.Threading;

namespace Muks.BackEnd
{
    public partial class BackendManager
    {
        private string _settingsIdAccount;
        private string _settingsIdValue;
        private long _settingsIdGeneration;
        private object _settingsIdRequest;

        private bool CanReadSettingsAccount()
        {
            return ReferenceEquals(_instance, this) && !_destroyCleanupDone && !IsOfflineOwner &&
                _isLogin && !IsSessionExpiryBlocked && _authenticationInFlight == null &&
                _gameDataTransport != null && _gameDataTransport.LoggedIn;
        }

        private bool TryBeginSettingsIdRequest(Func<bool> canApply, out object request,
            out string account, out long generation)
        {
            request = null;
            account = null;
            generation = 0;
            if (canApply != null && !canApply() || !CanReadSettingsAccount()) return false;
            account = _gameDataTransport.AccountInDate;
            if (string.IsNullOrWhiteSpace(account)) return false;
            generation = AuthenticationGeneration;
            request = new object();
            Interlocked.Exchange(ref _settingsIdRequest, request);
            _settingsIdValue = null;
            return true;
        }

        private bool TryConsumeSettingsIdRequest(object request, string account, long generation,
            Func<bool> canApply)
        {
            bool sessionCurrent = CanReadSettingsAccount() &&
                generation == AuthenticationGeneration &&
                string.Equals(account, _gameDataTransport.AccountInDate, StringComparison.Ordinal);
            return CompleteSettingsIdResponse(ref _settingsIdRequest, request, canApply, sessionCurrent);
        }

        private static bool ConsumeSettingsIdToken(ref object active, object expected)
            => ReferenceEquals(Interlocked.CompareExchange(ref active, null, expected), expected);

        private static bool CompleteSettingsIdResponse(ref object active, object expected,
            Func<bool> canApply, bool sessionCurrent)
        {
            if (!ConsumeSettingsIdToken(ref active, expected)) return false;
            return (canApply == null || canApply()) && sessionCurrent;
        }

        private void ClearSettingsId()
        {
            Interlocked.Exchange(ref _settingsIdRequest, null);
            _settingsIdAccount = null;
            _settingsIdValue = null;
        }

        private void BindSettingsId(string account, long generation, string value)
        {
            if (string.IsNullOrEmpty(account) || !CanReadSettingsAccount()) return;
            _settingsIdAccount = account;
            _settingsIdGeneration = generation;
            _settingsIdValue = SelectSettingsId(generation, AuthenticationGeneration, account,
                _gameDataTransport.AccountInDate, value, value);
        }

        private static string SelectSettingsId(long captured, long current, string owner, string active,
            string fetched, string cached)
        {
            if (captured != current || string.IsNullOrWhiteSpace(owner) ||
                !string.Equals(owner, active, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(fetched) ||
                !string.Equals(fetched, cached, StringComparison.Ordinal)) return null;
            foreach (char c in fetched)
                if (char.IsWhiteSpace(c) || char.IsControl(c) || c == '<' || c == '>') return null;
            return fetched;
        }

        public static string ReadSettingsGamerId()
        {
#if PANDA_QA_PLAYER
            return null;
#else
            var owner = _instance;
            if (!owner || string.IsNullOrEmpty(owner._settingsIdValue) || !owner.CanReadSettingsAccount())
                return null;
            return SelectSettingsId(owner._settingsIdGeneration, owner.AuthenticationGeneration,
                owner._settingsIdAccount, owner._gameDataTransport.AccountInDate,
                owner._settingsIdValue, UserInfo.GamerId);
#endif
        }
    }
}
