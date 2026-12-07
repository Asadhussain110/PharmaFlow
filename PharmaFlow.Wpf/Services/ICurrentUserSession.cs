using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    public interface ICurrentUserSession
    {
        User? CurrentUser { get; }
        bool IsAdmin { get; }
        void SetUser(User user);
        void Clear();
    }
}
