namespace NotBook.APIs.Setup
{
    // A named/keyed TimeProvider used for all NotBook business-time concerns: session
    // timer math, the grace period, LastSeen throttling, guest cleanup. Framework
    // internals (SignalR's keep-alive/timeout, the JWT bearer handler's own lifetime
    // check) keep using the ambient, unkeyed TimeProvider.System. Keeping them separate
    // means integration tests can jump this clock forward by 15 seconds or 25 minutes
    // without also fast-forwarding a live connection into timing out or a token into
    // looking expired.
    //
    // Application-layer classes (LiveSessionRegistry, AuthService, etc.) take a plain
    // TimeProvider constructor parameter — no reference to this class, no reference to
    // APIs at all. It's this file's job, at the composition root, to make sure that
    // parameter is filled with the *keyed* instance instead of whatever the container's
    // default TimeProvider happens to be. See ServiceRegistration.cs.
    public static class AppClock
    {
        public const string Key = "notbook-app-clock";
    }
}
