import type { HighlightColor } from '../api/types'

/** Vurgu renkleri: okuyucuda yarı saydam dolgu, listede düz çizgi. */
export const highlightColors: Record<HighlightColor, { label: string; fill: string; solid: string }> = {
  yellow: { label: 'Sarı', fill: 'rgba(250, 204, 21, .40)', solid: '#EAB308' },
  green: { label: 'Yeşil', fill: 'rgba(74, 222, 128, .35)', solid: '#22C55E' },
  blue: { label: 'Mavi', fill: 'rgba(96, 165, 250, .35)', solid: '#3B82F6' },
  pink: { label: 'Pembe', fill: 'rgba(244, 114, 182, .35)', solid: '#EC4899' },
  purple: { label: 'Mor', fill: 'rgba(167, 139, 250, .35)', solid: '#8B5CF6' },
}
