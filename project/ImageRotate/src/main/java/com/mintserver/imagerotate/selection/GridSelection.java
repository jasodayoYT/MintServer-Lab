package com.mintserver.imagerotate.selection;

public record GridSelection(int minU, int maxU, int minV, int maxV, GridPoint pos1, GridPoint pos2) {
    public GridSelection {
        if (minU > maxU || minV > maxV) {
            throw new IllegalArgumentException("Invalid grid bounds");
        }
    }

    public int width() {
        return maxU - minU + 1;
    }

    public int height() {
        return maxV - minV + 1;
    }

    public long area() {
        return (long) width() * height();
    }

    public boolean contains(GridPoint point) {
        return point.u() >= minU && point.u() <= maxU
                && point.v() >= minV && point.v() <= maxV;
    }

    public boolean hasOppositeCorners() {
        boolean firstMin = pos1.u() == minU && pos1.v() == minV;
        boolean firstMax = pos1.u() == maxU && pos1.v() == maxV;
        boolean secondMin = pos2.u() == minU && pos2.v() == minV;
        boolean secondMax = pos2.u() == maxU && pos2.v() == maxV;
        boolean firstOther = pos1.u() == minU && pos1.v() == maxV;
        boolean firstOther2 = pos1.u() == maxU && pos1.v() == minV;
        boolean secondOther = pos2.u() == minU && pos2.v() == maxV;
        boolean secondOther2 = pos2.u() == maxU && pos2.v() == minV;

        return (firstMin && secondMax) || (firstMax && secondMin)
                || (firstOther && secondOther2) || (firstOther2 && secondOther);
    }

    public record GridPoint(int u, int v) {
    }
}
