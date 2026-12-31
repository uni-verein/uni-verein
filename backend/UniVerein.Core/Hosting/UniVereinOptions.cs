using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Hosting;

public class UniVereinOptions
{
    public Edition? Edition { get; set; }

    public string? ReceiptStoragePath { get; set; }

    public ISet<Feature> DisabledFeatures { get; } = new HashSet<Feature>();

    public Action<IApplicationBuilder>? BeforeAuthentication { get; set; }

    public Action<AuthenticationBuilder>? ConfigureAuthentication { get; set; }
}
