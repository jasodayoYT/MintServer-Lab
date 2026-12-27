package com.mintserver.imagerotate.selection;

import org.junit.jupiter.api.Test;

import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

import static org.junit.jupiter.api.Assertions.*;

class GridLayoutValidatorTest {
    @Test
    void validatesThreeByTwoMapAcrossLandscapeWallRectangle() {
        List<Integer> ids = List.of(10, 11, 12, 13, 14, 15);
        Map<Integer, GridSelection.GridPoint> cells = new LinkedHashMap<>();
        cells.put(10, new GridSelection.GridPoint(5, 8));
        cells.put(11, new GridSelection.GridPoint(6, 8));
        cells.put(12, new GridSelection.GridPoint(7, 8));
        cells.put(13, new GridSelection.GridPoint(5, 7));
        cells.put(14, new GridSelection.GridPoint(6, 7));
        cells.put(15, new GridSelection.GridPoint(7, 7));

        GridLayoutValidator.Validation result = GridLayoutValidator.validate(
                3, 2, ids, cells,
                new GridSelection(5, 7, 7, 8,
                        new GridSelection.GridPoint(5, 8),
                        new GridSelection.GridPoint(7, 7))
        );

        assertTrue(result.valid(), result.message());
    }

    @Test
    void validatesPortraitSelectionWhenImageWidthRunsAlongSecondPlaneAxis() {
        List<Integer> ids = List.of(20, 21, 22, 23, 24, 25);
        Map<Integer, GridSelection.GridPoint> cells = new LinkedHashMap<>();
        cells.put(20, new GridSelection.GridPoint(3, 4));
        cells.put(21, new GridSelection.GridPoint(3, 5));
        cells.put(22, new GridSelection.GridPoint(3, 6));
        cells.put(23, new GridSelection.GridPoint(2, 4));
        cells.put(24, new GridSelection.GridPoint(2, 5));
        cells.put(25, new GridSelection.GridPoint(2, 6));

        GridLayoutValidator.Validation result = GridLayoutValidator.validate(
                3, 2, ids, cells,
                new GridSelection(2, 3, 4, 6,
                        new GridSelection.GridPoint(3, 4),
                        new GridSelection.GridPoint(2, 6))
        );

        assertTrue(result.valid(), result.message());
    }

    @Test
    void validatesTallWallImageWithReversedHorizontalAndVerticalSigns() {
        List<Integer> ids = List.of(60, 61, 62, 63, 64, 65);
        Map<Integer, GridSelection.GridPoint> cells = new LinkedHashMap<>();
        cells.put(60, new GridSelection.GridPoint(8, 2));
        cells.put(61, new GridSelection.GridPoint(7, 2));
        cells.put(62, new GridSelection.GridPoint(6, 2));
        cells.put(63, new GridSelection.GridPoint(8, 3));
        cells.put(64, new GridSelection.GridPoint(7, 3));
        cells.put(65, new GridSelection.GridPoint(6, 3));

        GridLayoutValidator.Validation result = GridLayoutValidator.validate(
                3, 2, ids, cells,
                new GridSelection(6, 8, 2, 3,
                        new GridSelection.GridPoint(8, 2),
                        new GridSelection.GridPoint(6, 3))
        );

        assertTrue(result.valid(), result.message());
    }

    @Test
    void validatesSingleRowAndSingleColumnImages() {
        Map<Integer, GridSelection.GridPoint> rowCells = Map.of(
                70, new GridSelection.GridPoint(0, 0),
                71, new GridSelection.GridPoint(1, 0),
                72, new GridSelection.GridPoint(2, 0)
        );
        GridLayoutValidator.Validation row = GridLayoutValidator.validate(
                3, 1, List.of(70, 71, 72), rowCells,
                new GridSelection(0, 2, 0, 0,
                        new GridSelection.GridPoint(0, 0),
                        new GridSelection.GridPoint(2, 0))
        );
        assertTrue(row.valid(), row.message());

        Map<Integer, GridSelection.GridPoint> columnCells = Map.of(
                80, new GridSelection.GridPoint(4, 2),
                81, new GridSelection.GridPoint(4, 1),
                82, new GridSelection.GridPoint(4, 0)
        );
        GridLayoutValidator.Validation column = GridLayoutValidator.validate(
                1, 3, List.of(80, 81, 82), columnCells,
                new GridSelection(4, 4, 0, 2,
                        new GridSelection.GridPoint(4, 2),
                        new GridSelection.GridPoint(4, 0))
        );
        assertTrue(column.valid(), column.message());
    }

    @Test
    void rejectsMissingFrameAndIncorrectHeight() {
        List<Integer> ids = List.of(30, 31, 32, 33, 34, 35);
        Map<Integer, GridSelection.GridPoint> cells = new LinkedHashMap<>();
        cells.put(30, new GridSelection.GridPoint(0, 1));
        cells.put(31, new GridSelection.GridPoint(1, 1));
        cells.put(32, new GridSelection.GridPoint(2, 1));
        cells.put(33, new GridSelection.GridPoint(0, 0));
        cells.put(34, new GridSelection.GridPoint(1, 0));

        GridLayoutValidator.Validation result = GridLayoutValidator.validate(
                3, 2, ids, cells,
                new GridSelection(0, 2, 0, 1,
                        new GridSelection.GridPoint(0, 1),
                        new GridSelection.GridPoint(2, 0))
        );

        assertFalse(result.valid());
        assertTrue(result.message().contains("額縁数"));
    }

    @Test
    void rejectsCornersThatDoNotDescribeOppositeSides() {
        List<Integer> ids = List.of(40, 41, 42, 43);
        Map<Integer, GridSelection.GridPoint> cells = Map.of(
                40, new GridSelection.GridPoint(0, 1),
                41, new GridSelection.GridPoint(1, 1),
                42, new GridSelection.GridPoint(0, 0),
                43, new GridSelection.GridPoint(1, 0)
        );
        GridLayoutValidator.Validation result = GridLayoutValidator.validate(
                2, 2, ids, cells,
                new GridSelection(0, 1, 0, 1,
                        new GridSelection.GridPoint(0, 1),
                        new GridSelection.GridPoint(1, 1))
        );

        assertFalse(result.valid());
        assertTrue(result.message().contains("対角"));
    }

    @Test
    void rejectsIncorrectMapOrderEvenWhenCellCountMatches() {
        List<Integer> ids = List.of(50, 51, 52, 53);
        Map<Integer, GridSelection.GridPoint> cells = Map.of(
                50, new GridSelection.GridPoint(0, 1),
                51, new GridSelection.GridPoint(1, 0),
                52, new GridSelection.GridPoint(1, 1),
                53, new GridSelection.GridPoint(0, 0)
        );
        GridLayoutValidator.Validation result = GridLayoutValidator.validate(
                2, 2, ids, cells,
                new GridSelection(0, 1, 0, 1,
                        new GridSelection.GridPoint(0, 1),
                        new GridSelection.GridPoint(1, 0))
        );

        assertFalse(result.valid());
        assertTrue(result.message().contains("配置"));
    }
}
