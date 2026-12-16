import type { ComponentPropsWithRef, CSSProperties, Key, ReactNode } from "react";
import styles from "./Table.module.less";

export interface TableColumn<TRow> {
  id: string;
  header: ReactNode;
  renderCell: (row: TRow) => ReactNode;
  align?: "start" | "center" | "end";
  width?: CSSProperties["width"];
  className?: string;
  isRowHeader?: boolean;
}

type TableProps<TRow> = Omit<ComponentPropsWithRef<"table">, "children"> & {
  caption?: ReactNode;
  columns: readonly TableColumn<TRow>[];
  rows: readonly TRow[];
  getRowKey: (row: TRow) => Key;
};

export function Table<TRow>({
  caption,
  columns,
  rows,
  getRowKey,
  className,
  ...props
}: TableProps<TRow>) {
  const classes = className ? `${styles.table} ${className}` : styles.table;

  return (
    <div className={styles.container}>
      <table className={classes} {...props}>
        {caption != null && <caption>{caption}</caption>}
        <thead>
          <tr>
            {columns.map((column) => (
              <th
                key={column.id}
                scope="col"
                className={column.className}
                data-align={column.align}
                style={{ width: column.width }}
              >
                {column.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={getRowKey(row)}>
              {columns.map((column) => {
                const Cell = column.isRowHeader ? "th" : "td";

                return (
                  <Cell
                    key={column.id}
                    scope={column.isRowHeader ? "row" : undefined}
                    className={column.className}
                    data-align={column.align}
                  >
                    {column.renderCell(row)}
                  </Cell>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
