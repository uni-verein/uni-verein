using System;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.DependencyInjection;

namespace UniVerein.Api.Security;

public class PlatformKeyXmlDecryptor : IXmlDecryptor
{
    private readonly IKeyProvider _keys;

    public PlatformKeyXmlDecryptor(IServiceProvider services)
    {
        _keys = services.GetRequiredService<IKeyProvider>();
    }

    public XElement Decrypt(XElement encryptedElement)
    {
        string value = encryptedElement.Element("value")?.Value
                       ?? throw new InvalidOperationException("The encrypted key ring entry has no value.");
        return XElement.Parse(PlatformKeyCipher.Decrypt(_keys, value));
    }
}
