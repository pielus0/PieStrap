using System.Windows;
using System.Windows.Media;

namespace PieStrap.Scenes;

/// <summary>Sahneyi bulunduğu alanı kaplayacak şekilde ölçekler. Kendi zamanlayıcısı yoktur; Advance çağrılınca ilerler.</summary>
internal sealed class SceneView : FrameworkElement
{
    private readonly Scene _scene;
    private double _time;

    public SceneView(string name, double startAt = 9)
    {
        _scene = Scene.Create(name);
        _time = startAt; // ilk karede hareketli parçalar sahneye dağılmış olsun
        ClipToBounds = true;
        IsHitTestVisible = false;
        AddVisualChild(_scene.Root);
        _scene.Update(_time);
    }

    public void Advance(double seconds)
    {
        _time += seconds;
        _scene.Update(_time);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _scene.Root;

    protected override System.Windows.Size ArrangeOverride(System.Windows.Size size)
    {
        var scale = Math.Max(size.Width / Scene.Width, size.Height / Scene.Height);
        _scene.FitCache(scale * VisualTreeHelper.GetDpi(this).DpiScaleX);
        // Konu sağda durduğu için dar alanda önce soldan kırpılır.
        _scene.Root.Transform = new MatrixTransform(scale, 0, 0, scale,
            (size.Width - Scene.Width * scale) * 0.7, (size.Height - Scene.Height * scale) * 0.6);
        return size;
    }
}
