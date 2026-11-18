namespace Devilution.Protocol;

/** Optional on old snapshots; required on a bound purchase. Clients copy it without interpreting its contents. */
public static class AuthoritativeStoreOfferIdentity
{
    public static bool IsValid(string value)
    {
        if (value.Length != 64) return false;
        foreach (var c in value)
            if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f')) return false;
        return true;
    }
}
