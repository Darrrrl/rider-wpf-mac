# Designer update latency

Edit → decoded preview image, debounce 150 ms included, warm host, Apple M4 Pro, LibreWPF 0.1.0-preview.69. Median and 90th percentile of 15 edits.

| Sample | Median ms | p90 ms | Host render ms (median) |
| --- | --- | --- | --- |
| Hello | 180 | 188 | 22 |
| Layouts | 186 | 196 | 25 |
| Mvvm | 186 | 194 | 27 |
| Styles | 187 | 191 | 27 |
| DataGridUserControl | 187 | 197 | 28 |
