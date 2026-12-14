using System.Collections.Generic;
using UnityEngine;

public static partial class LabCampaignBuilder
{
    enum Layout { FirstMarks, Slipstream, QuarterTurn, TransferWing }

    // Layouts select geometry and wall materials independently of the campaign's play order.
    static readonly Dictionary<Layout, (string Id, float CentreX, float HalfWidth, Vector3 Exit)> Layouts = new()
    {
        [Layout.FirstMarks] = ("first-marks", 6.5f, 13f, new Vector3(3, 0, 65.5f)),
        [Layout.Slipstream] = ("slipstream", 2f, 18f, new Vector3(13, 0, 94.3f)),
        [Layout.QuarterTurn] = ("quarter-turn", -1.5f, 23.5f, new Vector3(1.5f, 0, 68.05f)),
        [Layout.TransferWing] = ("transfer-wing", 1f, 19.5f, new Vector3(-10, 1.95f, 89.5f)),
    };

    static Material GuideFinish(Layout layout, Material foam, float width, float height)
    {
        // Include a blank gutter around each drawing, including the two rows of First Marks.
        Rect pixels = layout switch
        {
            Layout.FirstMarks   => Rect.MinMaxRect(  10,   5,  880, 473),
            Layout.Slipstream   => Rect.MinMaxRect( 891,  74, 1760, 420),
            Layout.QuarterTurn  => Rect.MinMaxRect(   4, 475,  882, 887),
            Layout.TransferWing => Rect.MinMaxRect( 886, 435, 1759, 887),
            _ => throw new System.ArgumentOutOfRangeException(nameof(layout))
        };
        return SoftPlayroomArt.PaintedPanel(Layouts[layout].Id, foam, pixels, width, height);
    }

    static void FirstMarks()
    {
        Deck("Arrival", 0, 0, 0, 6.4f, 8);
        StartWall(Layout.FirstMarks, "Arrival paint wall", -3.05f);
        Way(0, 0, 0, 0, false, 0, "roll forward");
        Deck("Measuring beam", 0, 0, 8, 1.65f, 8); Way(0, 0, 10, 0, false, 0, "one-metre cube steps");
        Deck("Measuring station", 0, 0, 15, 6, 6); Checkpoint(0, 0, 15, 0, 1);
        Arrow(0, 0, 16.6f, 0, false); Way(0, 0, 16, 0, false, 0, "align for stepping stones");
        Deck("Stone A", 0, 0, 21, 3.2f, 3); Way(0, 0, 21, 0, false, 1, "jump");
        Deck("Stone B", 2, 0, 25.4f, 3.2f, 3); Way(2, 0, 25.4f, 0, false, 2, "jump and steer right");
        Deck("Brake station", 3, 0, 30, 6, 6); Checkpoint(3, 0, 30, 1, 2);
        Arrow(4.5f, 0, 30, 1, false); Way(4, 0, 30, 1, false, 0, "turn east");
        Deck("East beam", 8.5f, 0, 30, 5, 1.8f); Way(8.5f, 0, 30, 1, false, 0, "cross beam");
        Deck("East turn", 14, 0, 30, 6, 6); Arrow(14, 0, 31.5f, 0, false); Way(14, 0, 31, 0, false, 0, "turn north");
        Deck("North stone A", 14, 0, 35.8f, 3.4f, 3); Way(14, 0, 35.8f, 0, false, 1, "jump");
        Deck("North stone B", 14, 0, 40.5f, 3.4f, 3.2f); Way(14, 0, 40.5f, 0, false, 1, "jump");
        Deck("West turn", 14, 0, 45.5f, 6, 7); Arrow(12.4f, 0, 45.5f, 3, false); Way(13, 0, 45.5f, 3, false, 0, "turn west");
        Deck("West beam", 8.5f, 0, 45.5f, 5, 1.8f); Way(8.5f, 0, 45.5f, 3, false, 0, "brake on beam");
        Deck("Final rest", 3, 0, 45.5f, 6, 6); Checkpoint(3, 0, 45.5f, 0, 3);
        Arrow(3, 0, 47, 0, false); Way(3, 0, 47, 0, false, 0, "face final stones");
        Deck("Final stone A", 3, 0, 52, 3.4f, 3); Way(3, 0, 52, 0, false, 2, "double jump if needed");
        Deck("Final stone B", 3, 0, 56.6f, 3.4f, 3); Way(3, 0, 56.6f, 0, false, 1, "jump");
        Deck("Exit corridor", 3, 0, 63, 5.2f, 10); Arrow(3, 0, 60.5f, 0, false);
        Way(3, 0, 61, 0, false, 1, "enter corridor");
    }

    static void Slipstream()
    {
        Deck("Acceleration bay", -9, 0, 0, 6, 10);
        StartWall(Layout.Slipstream, "Acceleration bay paint wall", -11.9f, 7);
        Way(-9, 0, 0, 0, true, 0, "switch to ball");
        Deck("Runway", -9, 0, 10, 5, 10); Checkpoint(-9, 0, 9, 0, 1);
        Arrow(-9, 0, 12, 0, false); Way(-9, 0, 13, 0, true, 0, "accelerate downhill");
        Ramp("Downhill", V(-9, 0, 15), V(-9, -2, 23), 5);
        Deck("Valley", -9, -2, 24.5f, 5, 3); Way(-9, -2, 24.5f, 0, true, 0, "hold speed in valley");
        Ramp("First launch", V(-9, -2, 26), V(-9, 3.8f, 34), 5, launch: true);
        Deck("Launch landing", -9, 0, 48.5f, 6, 7); Way(-9, 0, 48.5f, 0, true, 0, "ride the ramp to the landing");
        Deck("Brake platform", -9, 0, 55, 6, 6, 1); Checkpoint(-9, 0, 55, 1, 2);
        LandingWall("First launch backstop", -9, 58, 6);
        Arrow(-7.5f, 0, 55, 1, false); Way(-8, 0, 55, 1, false, 0, "brake and turn east");
        Deck("Brake beam", -3, 0, 55, 6, 1.8f); Way(-3, 0, 55, 1, false, 0, "cross beam");
        Deck("Brake stone A", 2.8f, 0, 55, 4, 4, 1); Way(2.8f, 0, 55, 1, false, 1, "small jump");
        Deck("Brake stone B", 8, 0, 55, 4, 4, 1); Way(8, 0, 55, 1, false, 1, "small jump");
        Deck("Second launch rest", 13, 0, 55, 6, 6); Checkpoint(13, 0, 55, 0, 3);
        Arrow(13, 0, 56.5f, 0, false); Way(13, 0, 56, 0, true, 0, "turn north and accelerate");
        Deck("Second runway", 13, 0, 62, 4.8f, 8); Way(13, 0, 63, 0, true, 0, "keep speed");
        Ramp("Second launch", V(13, 0, 66), V(13, 4.5f, 73), 4.8f, launch: true);
        Deck("Exit corridor", 13, 0, 90.4f, 5.2f, 12.8f); Way(13, 0, 88, 0, true, 0, "land and enter corridor");
    }

    static BoxCollider QuarterTurn()
    {
        Deck("Compass start", 0, 0, 0, 6, 8);
        StartWall(Layout.QuarterTurn, "Compass paint wall", -2.9f);
        Way(0, 0, 0, 0, false, 0, "head north");
        Deck("North beam", 0, 0, 8, 1.8f, 8); Way(0, 0, 10, 0, false, 0, "cross north");
        Deck("East junction", 0, 0, 15, 6, 6, 1); Arrow(1.5f, 0, 15, 1, false); Way(1, 0, 15, 1, false, 0, "turn east");
        Deck("East beam", 5, 0, 15, 4, 1.8f); Way(5, 0, 15, 1, false, 0, "cross east beam");
        Deck("East stone", 10, 0, 15, 3.2f, 3.2f, 1); Way(10, 0, 15, 1, false, 1, "jump east");
        Deck("North junction", 16, 0, 15, 6, 7); Checkpoint(16, 0, 15, 0, 1);
        Way(16, 0, 15, 1, false, 1, "jump to the north junction");
        Arrow(16, 0, 16.7f, 0, false); Way(16, 0, 17, 0, false, 0, "turn north");
        Deck("North stone A", 16, 0, 21.5f, 3.2f, 3.2f); Way(16, 0, 21.5f, 0, false, 1, "jump");
        Deck("North stone B", 16, 0, 26.35f, 3.2f, 3.2f); Way(16, 0, 26.35f, 0, false, 1, "jump");
        Deck("West junction", 16, 0, 33, 7, 7, 3); Way(16, 0, 33, 0, false, 1, "jump to the west junction");
        Arrow(14.3f, 0, 33, 3, false); Way(15, 0, 33, 3, false, 0, "turn west");
        Deck("West beam", 10.45f, 0, 33, 4.1f, 1.8f); Way(10.45f, 0, 33, 3, false, 0, "cross west beam");
        foreach (float x in new[] { 5.4f, .5f, -4.5f }) { Deck("West stone", x, 0, 33, 3.2f, 3.2f, 3); Way(x, 0, 33, 3, false, 1, "jump west"); }
        Deck("South junction", -11, 0, 33, 7, 7); Checkpoint(-11, 0, 33, 2, 2);
        Way(-11, 0, 33, 3, false, 1, "jump to the south junction");
        Arrow(-11, 0, 31.5f, 2, false); Way(-11, 0, 31.5f, 2, false, 0, "turn south");
        Deck("South beam", -11, 0, 26.8f, 1.8f, 5.4f); Way(-11, 0, 26.8f, 2, false, 0, "cross south beam");
        Deck("South stone", -11, 0, 21.1f, 3.2f, 3.2f, 3); Way(-11, 0, 21.1f, 2, false, 1, "jump south");
        Arrow(-11.5f, 0, 21.1f, 3, false); Way(-11.5f, 0, 21.1f, 3, false, 0, "turn west");
        Deck("Return junction", -19.7f, 0, 21.1f, 7, 6); Checkpoint(-19.7f, 0, 21.1f, 0, 3);
        Way(-19.7f, 0, 21.1f, 3, false, 2, "double jump around the divider");
        Arrow(-19.7f, 0, 22.15f, 0, false); Way(-19.7f, 0, 22.1f, 0, false, 0, "turn north");
        Deck("Return beam", -19.7f, 0, 28.6f, 1.8f, 9); Way(-19.7f, 0, 29.8f, 0, false, 0, "cross return beam");
        Deck("Return stone A", -19.7f, 0, 36.05f, 3.2f, 3.2f); Way(-19.7f, 0, 36.05f, 0, false, 1, "jump");
        Deck("Return stone B", -19.7f, 0, 40.6f, 3.2f, 3.2f); Way(-19.7f, 0, 40.6f, 0, false, 1, "jump");
        Deck("Final junction", -19.7f, 0, 47.05f, 6, 7, 1); Way(-19.7f, 0, 47.05f, 0, false, 1, "jump past the divider");
        Arrow(-18.2f, 0, 47.05f, 1, false); Way(-18.7f, 0, 47.05f, 1, false, 0, "turn east");
        Deck("Final east beam", -14.35f, 0, 47.05f, 4.7f, 1.8f); Way(-14.35f, 0, 47.05f, 1, false, 0, "cross east");
        Deck("Final stone A", -9, 0, 47.05f, 3.2f, 3.2f, 1); Way(-9, 0, 47.05f, 1, false, 1, "jump");
        Deck("Final stone B", -4.4f, 0, 47.05f, 3.2f, 3.2f, 1); Way(-4.4f, 0, 47.05f, 1, false, 1, "jump");
        Deck("Exit approach", 1.5f, 0, 47.05f, 5, 6); Way(1.5f, 0, 47.05f, 1, false, 1, "jump to the exit approach");
        Arrow(1.5f, 0, 48.55f, 0, false); Way(1.5f, 0, 48.05f, 0, false, 0, "turn north");
        Deck("Exit stone A", 1.5f, 0, 53.05f, 3.4f, 3); Way(1.5f, 0, 53.05f, 0, false, 1, "jump");
        Deck("Exit stone B", 1.5f, 0, 57.55f, 3.4f, 3); Way(1.5f, 0, 57.55f, 0, false, 1, "jump");
        Deck("Exit corridor", 1.5f, 0, 65.55f, 5.2f, 10); Way(1.5f, 0, 63.55f, 0, false, 1, "enter corridor");

        return SwitchbackDivider();
    }

    static void TransferWing()
    {
        Deck("Transfer arrival", 0, 0, 0, 6, 8);
        StartWall(Layout.TransferWing, "Transfer paint wall", -2.9f);
        Way(0, 0, 0, 0, false, 0, "head north");
        Deck("Precision beam", 0, 0, 8, 1.65f, 8); Way(0, 0, 10, 0, false, 0, "cross beam");
        Deck("Transfer stone A", 0, 0, 18, 3.2f, 3); Way(0, 0, 18, 0, false, 2, "double jump");
        Deck("Transfer stone B", 1.8f, 0, 22, 3.2f, 3.2f); Way(1.8f, 0, 22, 0, false, 1, "jump and steer");
        Deck("Transfer rest", 2, 0, 25.5f, 6, 3.8f); Checkpoint(2, 0, 25.5f, 1, 1);
        Arrow(3.5f, 0, 25.5f, 1, false); Way(3, 0, 25.5f, 1, false, 0, "turn east");
        Deck("Transfer beam", 8, 0, 25.5f, 6, 1.8f); Way(8, 0, 25.5f, 1, false, 0, "cross beam");
        Deck("Runway turn", 14, 0, 25.5f, 6, 7); Arrow(14, 0, 27.3f, 0, false); Way(14, 0, 27, 0, true, 0, "turn north, switch to ball");
        Deck("Transfer runway", 14, 0, 34, 5, 10); Way(14, 0, 36, 0, true, 0, "accelerate");
        Ramp("Transfer launch", V(14, 0, 39), V(14, 4.6f, 47), 5, launch: true);

        // Roll off the lip, then use the air jump near the apex to clear the 20.5 m gap.
        const float turnZ = 76f;
        Deck("Transfer landing", 14, 0, turnZ - 5.5f, 6, 6);
        Way(14, 0, turnZ - 5.5f, 0, true, 1, "air jump from ramp");
        Deck("Switchback rest", 14, 0, turnZ, 6, 5, 3); Checkpoint(14, 0, turnZ, 3, 2);
        LandingWall("Transfer launch backstop", 14, turnZ + 2.5f, 6);
        Way(14, 0, turnZ, 3, false, 0, "brake and turn west");

        var takeoff = Tread("Switchback stone", V(9.3f, 0, turnZ), Quaternion.Euler(0, -90, 0), 3.4f, 3.4f);
        TakeoffStripes(takeoff, 3.4f, 3.4f);
        Way(9.3f, 0, turnZ, 3, true, 0, "accelerate west from checkpoint");
        Vector3 exit = Layouts[Layout.TransferWing].Exit;
        Deck("Climb rest", exit.x, 0, turnZ, 7, 7); Checkpoint(exit.x, 0, turnZ, 0, 3);
        Way(exit.x, 0, turnZ, 3, true, 2, "running double jump across the gap");
        Way(exit.x, 0, turnZ + 1, 0, false, 0, "brake and turn north");

        Deck("Exit corridor", exit.x, exit.y, exit.z - 2.5f, 5.2f, 10);
        Way(exit.x, exit.y, exit.z - 5, 0, false, 2, "double jump up to the exit");
    }
}
