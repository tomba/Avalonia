using System.Collections.Generic;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Primitives;

public class ManagedPopupPositionerTests : ScopedTestBase
{
    // The anchor rectangle overlaps the 4 screens, so each corner lands on a different screen.
    // With no gravity the popup is centered on the anchor point and is slid back into the screen containing that point.
    [Theory]
    [InlineData(PopupAnchor.TopLeft, 600, 600)]
    [InlineData(PopupAnchor.TopRight, 1000, 600)]
    [InlineData(PopupAnchor.BottomLeft, 600, 1000)]
    [InlineData(PopupAnchor.BottomRight, 1000, 1000)]
    public void Uses_Screen_Containing_The_Anchor_Point(PopupAnchor anchor, double expectedX, double expectedY)
    {
        var popup = new MockManagedPopupPositionerPopup();
        var positioner = new ManagedPopupPositioner(popup);

        positioner.Update(new PopupPositionerParameters
        {
            Size = new Size(400, 400),
            AnchorRectangle = new Rect(900, 900, 200, 200),
            Anchor = anchor,
            Gravity = PopupGravity.None,
            ConstraintAdjustment = PopupPositionerConstraintAdjustment.All
        });

        Assert.Equal(new Point(expectedX, expectedY), popup.LastPosition);
    }

    // A popup below a point near the bottom of the screen, with a gap of 20 from the point, does
    // not fit and is flipped above the point. The gap must stay between the popup and the point,
    // or the popup covers the point: e.g. a tooltip at the pointer that takes the clicks.
    [Fact]
    public void Flipped_Popup_Inverts_Vertical_Offset()
    {
        var popup = new MockManagedPopupPositionerPopup();
        var positioner = new ManagedPopupPositioner(popup);

        positioner.Update(new PopupPositionerParameters
        {
            Size = new Size(100, 50),
            AnchorRectangle = new Rect(100, 960, 1, 1),
            Anchor = PopupAnchor.BottomLeft,
            Gravity = PopupGravity.BottomRight,
            Offset = new Point(0, 20),
            ConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipY
        });

        Assert.Equal(new Point(100, 960 - 20 - 50), popup.LastPosition);
    }

    // The same for a popup at the right of a point near the right edge, flipped to the left.
    [Fact]
    public void Flipped_Popup_Inverts_Horizontal_Offset()
    {
        var popup = new MockManagedPopupPositionerPopup();
        var positioner = new ManagedPopupPositioner(popup);

        positioner.Update(new PopupPositionerParameters
        {
            Size = new Size(100, 50),
            AnchorRectangle = new Rect(960, 100, 1, 1),
            Anchor = PopupAnchor.TopRight,
            Gravity = PopupGravity.BottomRight,
            Offset = new Point(10, 0),
            ConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipX
        });

        Assert.Equal(new Point(960 - 10 - 100, 100), popup.LastPosition);
    }

    private sealed class MockManagedPopupPositionerPopup : IManagedPopupPositionerPopup
    {
        // Four screens arranged in a 2x2 grid, meeting at (1000, 1000).
        public IReadOnlyList<ManagedPopupPositionerScreenInfo> Screens { get; } =
        [
            new(new Rect(0, 0, 1000, 1000), new Rect(0, 0, 1000, 1000)),
            new(new Rect(1000, 0, 1000, 1000), new Rect(1000, 0, 1000, 1000)),
            new(new Rect(0, 1000, 1000, 1000), new Rect(0, 1000, 1000, 1000)),
            new(new Rect(1000, 1000, 1000, 1000), new Rect(1000, 1000, 1000, 1000))
        ];

        public Rect ParentClientAreaScreenGeometry => new(0, 0, 1000, 1000);

        public double Scaling => 1.0;

        public Point LastPosition { get; private set; }

        public Size LastSize { get; private set; }

        public void MoveAndResize(Point devicePoint, Size virtualSize)
        {
            LastPosition = devicePoint;
            LastSize = virtualSize;
        }
    }
}
