using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;

namespace UniVerein.Api.Security;

public class PlatformKeyXmlEncryptor : IXmlEncryptor
{
    private readonly IKeyProvider _keys;

    public PlatformKeyXmlEncryptor(IKeyProvider keys)
    {
        _keys = keys;
    }

    public EncryptedXmlInfo Encrypt(XElement plaintextElement)
    {
        string encrypted = PlatformKeyCipher.Encrypt(_keys, plaintextElement.ToString(SaveOptions.DisableFormatting));
        XElement element = new("encryptedKey", new XElement("value", encrypted));
        return new EncryptedXmlInfo(element, typeof(PlatformKeyXmlDecryptor));
    }
}
