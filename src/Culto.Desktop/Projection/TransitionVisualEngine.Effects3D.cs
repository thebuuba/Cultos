using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Culto.Core;

namespace Culto.Desktop.Projection;

internal sealed partial class TransitionVisualEngine
{
    private Grid _threeDHost = null!;
    private Viewport3D _viewport3D = null!;
    private PerspectiveCamera _camera3D = null!;
    private Model3DGroup _sceneGroup3D = null!;
    private GeometryModel3D _faceA3D = null!;
    private GeometryModel3D _faceB3D = null!;
    private AxisAngleRotation3D _rotAxisA3D = null!;
    private AxisAngleRotation3D _rotAxisB3D = null!;
    private RotateTransform3D _rotTransformA3D = null!;
    private RotateTransform3D _rotTransformB3D = null!;
    private double _lastAspect3D = -1;
    private string _lastStyle3D = "";
    private string _lastDir3D = "";

    private void Initialize3DVisuals()
    {
        _camera3D = new PerspectiveCamera
        {
            Position = new Point3D(0, 0, 2.2),
            LookDirection = new Vector3D(0, 0, -1),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 45
        };

        _rotAxisA3D = new AxisAngleRotation3D();
        _rotAxisB3D = new AxisAngleRotation3D();
        _rotTransformA3D = new RotateTransform3D(_rotAxisA3D);
        _rotTransformB3D = new RotateTransform3D(_rotAxisB3D);
        _faceA3D = new GeometryModel3D { Transform = _rotTransformA3D };
        _faceB3D = new GeometryModel3D { Transform = _rotTransformB3D };

        _sceneGroup3D = new Model3DGroup();
        _sceneGroup3D.Children.Add(new AmbientLight(Color.FromRgb(185, 190, 200)));
        _sceneGroup3D.Children.Add(new DirectionalLight(Color.FromRgb(115, 120, 130), new Vector3D(0.18, -0.22, -1.0)));
        _sceneGroup3D.Children.Add(_faceA3D);
        _sceneGroup3D.Children.Add(_faceB3D);

        _viewport3D = new Viewport3D { Camera = _camera3D, IsHitTestVisible = false };
        _viewport3D.Children.Add(new ModelVisual3D { Content = _sceneGroup3D });

        _threeDHost = new Grid
        {
            Background = Brushes.Black,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            ClipToBounds = true
        };
        _threeDHost.Children.Add(_viewport3D);
        OverlayRoot.Children.Add(_threeDHost);
    }

    private FrameworkElement? _cached3DOutgoing;
    private FrameworkElement? _cached3DIncoming;
    private string? _cached3DStyle;
    private bool _cached3DVertical;

    private void Hide3DOverlay()
    {
        if (_threeDHost is not null) _threeDHost.Visibility = Visibility.Collapsed;
        if (_faceA3D is not null) { _faceA3D.Material = null; _faceA3D.BackMaterial = null; }
        if (_faceB3D is not null) { _faceB3D.Material = null; _faceB3D.BackMaterial = null; }
        _cached3DOutgoing = null;
        _cached3DIncoming = null;
        _cached3DStyle = null;
    }

    private void Apply3D(FrameworkElement outgoing, FrameworkElement incoming, double progress, double width, double height,
        ThreeDTransitionOptions options, string direction)
    {
        if (progress <= 0.001 || progress >= 0.999)
        {
            _threeDHost.Visibility = Visibility.Collapsed;
            outgoing.Opacity = progress >= 0.999 ? 0 : 1;
            incoming.Opacity = 1;
            incoming.RenderTransform = outgoing.RenderTransform = Transform.Identity;
            return;
        }

        _threeDHost.Visibility = Visibility.Visible;
        var aspect = Math.Max(0.25, width / Math.Max(1, height));
        var eased = EaseInOutCubic(progress);

        // Door mode reveals the live incoming scene directly behind the swinging 3D doors.
        bool isDoor = options.Style == "Door";
        _threeDHost.Background = isDoor ? Brushes.Transparent : Brushes.Black;
        outgoing.Opacity = isDoor ? 0.001 : 1;
        incoming.Opacity = 1;
        outgoing.RenderTransform = Transform.Identity;
        if (isDoor)
        {
            var depthScale = 0.93 + 0.07 * eased;
            ApplyScaleTransform(incoming, depthScale, depthScale);
        }
        else
        {
            incoming.RenderTransform = Transform.Identity;
        }

        // Field of view from perspective slider (25..85 -> 30..64 degrees).
        double fov = 26.0 + options.Perspective * 0.44;
        _camera3D.FieldOfView = fov;
        double halfFovRad = fov * 0.5 * Math.PI / 180.0;
        // Exact distance where a quad of width=aspect fills the viewport horizontally.
        double baseDistance = (aspect * 0.5) / Math.Tan(halfFovRad);

        bool vertical = direction is "Up" or "Down";
        double sign = direction is "Right" or "Down" ? 1.0 : -1.0;

        if (Math.Abs(aspect - _lastAspect3D) > 0.002 || _lastStyle3D != options.Style || _lastDir3D != direction)
        {
            Rebuild3DMeshes(aspect, options.Style, direction);
            _lastAspect3D = aspect;
            _lastStyle3D = options.Style;
            _lastDir3D = direction;
        }

        var halfW = aspect * 0.5;
        var halfH = 0.5;

        bool materialsDirty = !ReferenceEquals(_cached3DOutgoing, outgoing)
            || !ReferenceEquals(_cached3DIncoming, incoming)
            || _cached3DStyle != options.Style
            || _cached3DVertical != vertical;

        if (materialsDirty)
        {
            _cached3DOutgoing = outgoing;
            _cached3DIncoming = incoming;
            _cached3DStyle = options.Style;
            _cached3DVertical = vertical;

            if (options.Style is "Cube" or "Flip")
            {
                var outBrush = new VisualBrush(outgoing) { Stretch = Stretch.Fill };
                var inBrush = new VisualBrush(incoming) { Stretch = Stretch.Fill };
                ConfigureCachedVisualBrush(outBrush);
                ConfigureCachedVisualBrush(inBrush);
                _faceA3D.Material = new DiffuseMaterial(outBrush);
                _faceA3D.BackMaterial = null;
                _faceB3D.Material = new DiffuseMaterial(inBrush);
                _faceB3D.BackMaterial = null;
            }
            else
            {
                var leftBrush = new VisualBrush(outgoing)
                {
                    Stretch = Stretch.Fill,
                    Viewbox = vertical ? new Rect(0, 0, 1, 0.5) : new Rect(0, 0, 0.5, 1),
                    ViewboxUnits = BrushMappingMode.RelativeToBoundingBox
                };
                var rightBrush = new VisualBrush(outgoing)
                {
                    Stretch = Stretch.Fill,
                    Viewbox = vertical ? new Rect(0, 0.5, 1, 0.5) : new Rect(0.5, 0, 0.5, 1),
                    ViewboxUnits = BrushMappingMode.RelativeToBoundingBox
                };
                ConfigureCachedVisualBrush(leftBrush);
                ConfigureCachedVisualBrush(rightBrush);
                var matA = new DiffuseMaterial(leftBrush);
                var matB = new DiffuseMaterial(rightBrush);
                _faceA3D.Material = matA; _faceA3D.BackMaterial = matA;
                _faceB3D.Material = matB; _faceB3D.BackMaterial = matB;
            }
        }

        if (options.Style == "Cube")
        {
            double angle = 90.0 * eased * sign;
            double pivotDepth = vertical ? halfH : halfW;
            var axis = vertical ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
            // Subtle pull-back at 45 degrees so cube corners stay framed cleanly.
            double pullBack = Math.Sin(eased * Math.PI) * pivotDepth * 0.42;
            _camera3D.Position = new Point3D(0, 0, baseDistance + pullBack);
            Update3DRotation(_rotTransformA3D, _rotAxisA3D, axis, angle, 0, 0, -pivotDepth);
            Update3DRotation(_rotTransformB3D, _rotAxisB3D, axis, angle, 0, 0, -pivotDepth);
        }
        else if (options.Style == "Flip")
        {
            double angle = 180.0 * eased * sign;
            var axis = vertical ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
            double pullBack = Math.Sin(eased * Math.PI) * (vertical ? halfH : halfW) * 0.65;
            _camera3D.Position = new Point3D(0, 0, baseDistance + pullBack);
            Update3DRotation(_rotTransformA3D, _rotAxisA3D, axis, angle, 0, 0, 0);
            Update3DRotation(_rotTransformB3D, _rotAxisB3D, axis, angle, 0, 0, 0);
        }
        else // Door
        {
            double openAngle = 96.0 * eased;
            _camera3D.Position = new Point3D(0, 0, baseDistance);
            if (vertical)
            {
                var axis = new Vector3D(1, 0, 0);
                Update3DRotation(_rotTransformA3D, _rotAxisA3D, axis, -openAngle, 0, halfH, 0);
                Update3DRotation(_rotTransformB3D, _rotAxisB3D, axis, openAngle, 0, -halfH, 0);
            }
            else
            {
                var axis = new Vector3D(0, 1, 0);
                Update3DRotation(_rotTransformA3D, _rotAxisA3D, axis, openAngle, -halfW, 0, 0);
                Update3DRotation(_rotTransformB3D, _rotAxisB3D, axis, -openAngle, halfW, 0, 0);
            }
        }
    }

    private static void ConfigureCachedVisualBrush(VisualBrush brush)
    {
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear);
        RenderOptions.SetCachingHint(brush, CachingHint.Cache);
        RenderOptions.SetCacheInvalidationThresholdMinimum(brush, 0.25);
        RenderOptions.SetCacheInvalidationThresholdMaximum(brush, 4.0);
    }

    private static void Update3DRotation(RotateTransform3D transform, AxisAngleRotation3D axisRotation,
        Vector3D axis, double angle, double centerX, double centerY, double centerZ)
    {
        axisRotation.Axis = axis;
        axisRotation.Angle = angle;
        transform.CenterX = centerX;
        transform.CenterY = centerY;
        transform.CenterZ = centerZ;
    }

    private void Rebuild3DMeshes(double aspect, string style, string direction)
    {
        double hw = aspect * 0.5;
        double hh = 0.5;

        if (style == "Cube")
        {
            // Face A: front plane at z = 0
            _faceA3D.Geometry = CreateQuad(
                new Point3D(-hw, -hh, 0), new Point3D(hw, -hh, 0),
                new Point3D(hw, hh, 0), new Point3D(-hw, hh, 0));

            // Face B: adjacent cube face perpendicular to Face A along the chosen travel direction
            _faceB3D.Geometry = direction switch
            {
                "Right" => CreateQuad(
                    new Point3D(-hw, -hh, -aspect), new Point3D(-hw, -hh, 0),
                    new Point3D(-hw, hh, 0), new Point3D(-hw, hh, -aspect)),
                "Up" => CreateQuad(
                    new Point3D(-hw, -hh, -1), new Point3D(hw, -hh, -1),
                    new Point3D(hw, -hh, 0), new Point3D(-hw, -hh, 0)),
                "Down" => CreateQuad(
                    new Point3D(-hw, hh, 0), new Point3D(hw, hh, 0),
                    new Point3D(hw, hh, -1), new Point3D(-hw, hh, -1)),
                _ => CreateQuad( // Left
                    new Point3D(hw, -hh, 0), new Point3D(hw, -hh, -aspect),
                    new Point3D(hw, hh, -aspect), new Point3D(hw, hh, 0))
            };
        }
        else if (style == "Flip")
        {
            _faceA3D.Geometry = CreateQuad(
                new Point3D(-hw, -hh, 0.001), new Point3D(hw, -hh, 0.001),
                new Point3D(hw, hh, 0.001), new Point3D(-hw, hh, 0.001));

            bool vertical = direction is "Up" or "Down";
            _faceB3D.Geometry = vertical
                ? CreateQuad(
                    new Point3D(-hw, hh, -0.001), new Point3D(hw, hh, -0.001),
                    new Point3D(hw, -hh, -0.001), new Point3D(-hw, -hh, -0.001))
                : CreateQuad(
                    new Point3D(hw, -hh, -0.001), new Point3D(-hw, -hh, -0.001),
                    new Point3D(-hw, hh, -0.001), new Point3D(hw, hh, -0.001));
        }
        else // Door
        {
            bool vertical = direction is "Up" or "Down";
            if (vertical)
            {
                _faceA3D.Geometry = CreateQuad(
                    new Point3D(-hw, 0, 0), new Point3D(hw, 0, 0),
                    new Point3D(hw, hh, 0), new Point3D(-hw, hh, 0));
                _faceB3D.Geometry = CreateQuad(
                    new Point3D(-hw, -hh, 0), new Point3D(hw, -hh, 0),
                    new Point3D(hw, 0, 0), new Point3D(-hw, 0, 0));
            }
            else
            {
                _faceA3D.Geometry = CreateQuad(
                    new Point3D(-hw, -hh, 0), new Point3D(0, -hh, 0),
                    new Point3D(0, hh, 0), new Point3D(-hw, hh, 0));
                _faceB3D.Geometry = CreateQuad(
                    new Point3D(0, -hh, 0), new Point3D(hw, -hh, 0),
                    new Point3D(hw, hh, 0), new Point3D(0, hh, 0));
            }
        }
    }

    private static MeshGeometry3D CreateQuad(Point3D bl, Point3D br, Point3D tr, Point3D tl)
    {
        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(bl);
        mesh.Positions.Add(br);
        mesh.Positions.Add(tr);
        mesh.Positions.Add(tl);
        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(1, 0));
        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(1); mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(3);
        mesh.Freeze();
        return mesh;
    }
}
