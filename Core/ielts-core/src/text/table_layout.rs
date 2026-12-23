//! The calculations of a table whose cells can span rows and columns.

use crate::Num;
use crate::model::BlockTable;

/// Where a cell of a table is and how many rows and columns it covers.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Record)]
pub struct CellPlacement {
    pub row: Num,
    pub column: Num,
    pub row_span: Num,
    pub column_span: Num,
}

#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct TablePlacement {
    /// The places of all cells in the order of the table.
    pub cells: Vec<Vec<CellPlacement>>,
    pub columns: Num,
}

/// The height that a cell needs.
#[derive(Debug, Clone, Copy, PartialEq, uniffi::Record)]
pub struct CellHeight {
    pub place: CellPlacement,
    pub height: f64,
}

/// More columns than this are a mistake. HTML has the same limit.
const MAXIMUM_COLUMN_SPAN: Num = 1000;

#[uniffi::export]
impl BlockTable {
    /// Every cell fills the next free place, following the same rules as HTML.
    pub fn placement(&self) -> TablePlacement {
        let row_count = self.rows.len() as Num;
        // For every column, the first row that is still free.
        let mut free: Vec<Num> = Vec::new();
        let mut cells = Vec::with_capacity(self.rows.len());
        for (row, content) in (0..).zip(&self.rows) {
            let mut column = 0;
            let mut placed = Vec::with_capacity(content.len());
            for cell in content {
                while free.get(column).is_some_and(|free| *free > row) {
                    column += 1;
                }
                let row_span = cell.row_span.clamp(1, row_count - row);
                let column_span = cell.column_span.clamp(1, MAXIMUM_COLUMN_SPAN);
                placed.push(CellPlacement {
                    row,
                    column: column as Num,
                    row_span,
                    column_span,
                });
                let end = column + column_span as usize;
                free.resize(free.len().max(end), 0);
                for free in &mut free[column..end] {
                    *free = (*free).max(row + row_span);
                }
                column = end;
            }
            cells.push(placed);
        }
        TablePlacement {
            cells,
            columns: free.len() as Num,
        }
    }
}

/// Narrow columns keep their ideal width; the others share what is left.
#[uniffi::export]
pub fn distribute_widths(ideal: &[f64], available: f64) -> Vec<f64> {
    let mut widths = ideal.to_vec();
    if ideal.iter().sum::<f64>() <= available {
        return widths;
    }
    let mut open: Vec<_> = (0..ideal.len()).collect();
    let mut space = available;
    while !open.is_empty() {
        let share = space / open.len() as f64;
        let (fitting, wide): (Vec<_>, Vec<_>) =
            open.iter().partition(|column| ideal[**column] <= share);
        if fitting.is_empty() {
            for column in wide {
                widths[column] = share.max(0.0);
            }
            break;
        }
        for column in fitting {
            space -= ideal[column];
        }
        open = wide;
    }
    widths
}

/// The height of every row. A cell that spans several rows makes the last of them higher when it needs more room.
#[uniffi::export]
pub fn row_heights(rows: Num, cells: &[CellHeight]) -> Vec<f64> {
    let mut heights = vec![0.0; usize::try_from(rows).unwrap_or(0)];
    for is_spanning in [false, true] {
        for CellHeight { place, height } in cells {
            if (place.row_span > 1) != is_spanning {
                continue;
            }
            let (Ok(start), Ok(count)) =
                (usize::try_from(place.row), usize::try_from(place.row_span))
            else {
                continue;
            };
            let covered = heights.iter_mut().skip(start).take(count);
            let covered: Vec<_> = covered.collect();
            let missing = height - covered.iter().map(|height| **height).sum::<f64>();
            if missing > 0.0
                && let Some(last) = covered.into_iter().next_back()
            {
                *last += missing;
            }
        }
    }
    heights
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::TableCell;

    fn place(row: Num, column: Num, row_span: Num, column_span: Num) -> CellPlacement {
        CellPlacement {
            row,
            column,
            row_span,
            column_span,
        }
    }

    /// Every cell is given by the rows and columns that it spans.
    fn table(rows: &[&[(Num, Num)]]) -> TablePlacement {
        let cell = |(row_span, column_span): &(Num, Num)| TableCell {
            blocks: vec![],
            is_header: false,
            column_span: *column_span,
            row_span: *row_span,
        };
        let rows = rows.iter().map(|row| row.iter().map(cell).collect());
        BlockTable {
            bordered: true,
            rows: rows.collect(),
        }
        .placement()
    }

    #[test]
    fn cells_fill_the_next_free_place() {
        let placement = table(&[&[(2, 1), (1, 2)], &[(1, 1), (5, 1)], &[(1, 3)]]);
        assert_eq!(placement.columns, 3);
        assert_eq!(
            placement.cells,
            [
                vec![place(0, 0, 2, 1), place(0, 1, 1, 2)],
                // The last cell can't be higher than the table.
                vec![place(1, 1, 1, 1), place(1, 2, 2, 1)],
                vec![place(2, 0, 1, 3)],
            ]
        );
    }

    #[test]
    fn impossible_spans_are_corrected() {
        let placement = table(&[&[(0, 0), (-3, -3), (1, Num::MAX), (1, 1)]]);
        let cells = [
            place(0, 0, 1, 1),
            place(0, 1, 1, 1),
            place(0, 2, 1, 1000),
            place(0, 1002, 1, 1),
        ];
        assert_eq!(placement.cells, [cells]);
        assert_eq!(placement.columns, 1003);
        assert_eq!(table(&[]).columns, 0);
        assert_eq!(
            table(&[&[], &[(1, 1)]]).cells,
            [vec![], vec![place(1, 0, 1, 1)]]
        );
    }

    #[test]
    fn narrow_columns_keep_their_width() {
        assert_eq!(distribute_widths(&[10.0, 20.0], 30.0), [10.0, 20.0]);
        assert_eq!(
            distribute_widths(&[10.0, 200.0, 100.0], 130.0),
            [10.0, 60.0, 60.0]
        );
        assert_eq!(
            distribute_widths(&[10.0, 200.0, 50.0], 130.0),
            [10.0, 70.0, 50.0]
        );
        assert_eq!(distribute_widths(&[10.0, 20.0], -5.0), [0.0, 0.0]);
        assert!(distribute_widths(&[], -5.0).is_empty());
    }

    #[test]
    fn spanning_cells_make_the_last_row_higher() {
        let cell = |place, height| CellHeight { place, height };
        let cells = [
            cell(place(0, 0, 2, 1), 50.0),
            cell(place(0, 1, 1, 1), 20.0),
            cell(place(1, 1, 1, 1), 10.0),
            cell(place(1, 2, 2, 1), 30.0),
            cell(place(2, 0, 1, 1), 5.0),
        ];
        assert_eq!(row_heights(3, &cells), [20.0, 30.0, 5.0]);
        // Cells outside the table don't matter.
        let outside = [
            cell(place(2, 0, 1, 1), 9.0),
            cell(place(-1, 0, 1, 1), 9.0),
            cell(place(1, 0, 4, 1), 9.0),
        ];
        assert_eq!(row_heights(2, &outside), [0.0, 9.0]);
        assert!(row_heights(-1, &outside).is_empty());
    }
}
