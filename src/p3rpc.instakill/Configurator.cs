using System.ComponentModel;
using Reloaded.Mod.Interfaces;

namespace p3rpc.instakill;

/// <summary>What Reloaded-II's "Configure Mod" window edits.</summary>
public class ConfigPage : Config, IUpdatableConfigurable
{
    [Browsable(false), System.Text.Json.Serialization.JsonIgnore] public string ConfigName => "Insta-Kill settings";
    [Browsable(false), System.Text.Json.Serialization.JsonIgnore] public Action Save => Write;
    public event Action<IUpdatableConfigurable>? ConfigurationUpdated { add { } remove { } }

    public ConfigPage() { }
    public ConfigPage(string path)
    {
        var c = Load(path);
        foreach (var p in typeof(Config).GetProperties()) p.SetValue(this, p.GetValue(c));
    }
}

public class Configurator : IConfiguratorV3
{
    public const string FileName = "Config.json";
    private string _dir = "";
    private IConfigurable[]? _pages;

    public void SetModDirectory(string modDirectory) { }
    public void SetConfigDirectory(string configDirectory) => _dir = configDirectory;
    public void SetContext(in ConfiguratorContext context) { }
    public void Migrate(string oldDirectory, string newDirectory) { }
    public bool TryRunCustomConfiguration() => false;
    public IConfigurable[] GetConfigurations() => _pages ??= new IConfigurable[] { new ConfigPage(Path.Combine(_dir, FileName)) };
}
