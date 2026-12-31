using System.Windows.Markup;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A translated text in XAML: {local:Say 'Buscar'}.</summary>
public sealed class SayExtension(string text) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) => L.T(text);
}
