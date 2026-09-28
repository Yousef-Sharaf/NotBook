namespace NotBook.Application.Presence
{
    public interface IPresenceNotifier
    {
        Task CountsChangedAsync(PresenceCountsDto counts);
    }
}
