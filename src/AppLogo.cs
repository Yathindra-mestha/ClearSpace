using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace ClearSpace;

public sealed class AppLogo : IValueConverter
{
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
    static extern uint ExtractIconEx(string file, int index, IntPtr large, out IntPtr small, uint count);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    public object Convert(object value, Type target, object parameter, CultureInfo culture)
    {
        if(value is not InstalledApp app) return DependencyProperty.UnsetValue;
        try
        {
            var path=Environment.ExpandEnvironmentVariables(app.DisplayIcon);
            int index=0;
            int comma=path.LastIndexOf(',');
            if(comma>=0 && int.TryParse(path[(comma+1)..],out index)) path=path[..comma];
            path=path.Trim().Trim('"');
            if(path.Length<3 || path[1..3]!=@":\" || !File.Exists(path))
            {
                path=app.Uninstaller().FileName;
                index=0;
            }
            if(ExtractIconEx(path,index,IntPtr.Zero,out var handle,1)==1 && handle!=IntPtr.Zero)
            {
                try
                {
                    var source=Imaging.CreateBitmapSourceFromHIcon(handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
                finally { DestroyIcon(handle); }
            }
        }
        catch(Exception) { /* Missing or invalid icons use the built-in app symbol. */ }
        return DependencyProperty.UnsetValue;
    }

    public object ConvertBack(object value,Type target,object parameter,CultureInfo culture) => Binding.DoNothing;
}
