export function formatRatio(ratio: number, language: string): string {
  return ratio.toLocaleString(language, { minimumFractionDigits: 1, maximumFractionDigits: 1 });
}
