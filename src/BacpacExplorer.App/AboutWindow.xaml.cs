using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Navigation;
using BacpacExplorer.App.Localization;
using Microsoft.Extensions.Logging;

namespace BacpacExplorer.App;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();

        var assembly = typeof(AboutWindow).Assembly;
        var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .ToDictionary(attribute => attribute.Key, attribute => attribute.Value);
        var unavailable = AppText.Get("AboutUnavailable");
        ProductText.Text = assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product;
        VersionText.Text = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0] ?? assembly.GetName().Version?.ToString() ?? unavailable;
        CommitText.Text = metadata.TryGetValue("CommitHash", out var commit) && !string.IsNullOrWhiteSpace(commit)
            ? commit : unavailable;
        AuthorText.Text = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company;
        LicenseText.Text = metadata["License"];
        CopyrightText.Text = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;
        RepositoryLink.NavigateUri = new Uri(metadata["RepositoryUrl"]!);
        RepositoryText.Text = RepositoryLink.NavigateUri.AbsoluteUri;
    }

    private void RepositoryLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            App.LoggerFactory.CreateLogger<AboutWindow>().LogWarning(exception, "Could not open repository link");
            MessageBox.Show(this, AppText.Get("AboutLinkFailed"), Title,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
