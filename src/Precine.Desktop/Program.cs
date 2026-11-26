namespace Precine.Desktop;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main()
    {
        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();
        try { Application.Run(new EmployeeForm()); }
        catch (ArgumentException error) { MessageBox.Show(error.Message, "Cấu hình Precine", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
