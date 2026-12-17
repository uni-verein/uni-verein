namespace UniVerein.Api.Security;

public interface IKeyProvider
{
    byte[] GetEncryptionKey();

    byte[] GetHmacKey();

    byte[] GetJwtSigningKey();
}
