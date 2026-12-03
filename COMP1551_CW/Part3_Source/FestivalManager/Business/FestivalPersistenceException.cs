
namespace FestivalManager.Business;

/// <summary>Storage failure exposed without tying the UI to MySQL types.</summary>
public sealed class FestivalPersistenceException : Exception
{
    public FestivalPersistenceException(string message, Exception inner)
        : base(message, inner) { }
}
