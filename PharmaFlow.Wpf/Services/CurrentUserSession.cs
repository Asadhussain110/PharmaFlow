using System;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    /// <summary>
    /// Session singleton that carries the currently logged-in user.
    /// </summary>
    public sealed class CurrentUserSession : ICurrentUserSession
    {
        private User? _currentUser;

        public User? CurrentUser => _currentUser;
        public bool IsAdmin => _currentUser?.Role == UserRole.Admin;
        public bool IsLoggedIn => _currentUser != null;

        public void SetUser(User user)
        {
            _currentUser = user ?? throw new ArgumentNullException(nameof(user));
        }

        public void Clear() => _currentUser = null;
    }
}
