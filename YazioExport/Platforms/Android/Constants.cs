using System;
using System.Collections.Generic;
using System.Text;

namespace YazioExport.Platforms.Android;

internal static class Constants
{
    private const string ClientId = "1092906670742-iiu74ddil8orbg6o66cj6csn131kdi2v";
    public const string FullClientId = ClientId + ".apps.googleusercontent.com";
    public const string NamespacedFullClientId = $"com.googleusercontent.apps.{ClientId}";
}
