using System.Threading.Tasks;

namespace PharmaFlow.Wpf.Services
{
    public interface IAIInsightService
    {
        Task<string?> GetCachedInsightAsync();
        Task<string?> RunDailyInsightAsync();
    }
}
