namespace Devilution.Server.Simulation;

/** Suspends wall-clock pacing without changing simulation time or accumulated command identity. */
public interface IPausableAuthoritativeClock
{
    ulong SetPaused(bool value);
}
