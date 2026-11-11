import { useSeries, useTags } from '../api/hooks'
import { Field, inputClass } from './ui'

/** Kitap ekleme/düzenleme formunda seri, seri sırası ve etiketler (var olanlardan öneriyle). */
export function SeriesTagsFields({ series, seriesIndex, tags, onChange }: {
  series: string; seriesIndex: string; tags: string
  onChange: (patch: Partial<{ series: string; seriesIndex: string; tags: string }>) => void
}) {
  const allSeries = useSeries()
  const allTags = useTags()
  const typed = tags.split(',').map((t) => t.trim().toLocaleLowerCase('tr-TR'))
  const suggestions = (allTags.data ?? []).filter((t) => !typed.includes(t.name.toLocaleLowerCase('tr-TR'))).slice(0, 12)
  return (
    <>
      <Field label="Seri">
        <input className={inputClass} list="seri-onerileri" value={series} placeholder="ör. Yüzüklerin Efendisi" onChange={(e) => onChange({ series: e.target.value })} />
        <datalist id="seri-onerileri">{allSeries.data?.map((s) => <option key={s.id} value={s.name} />)}</datalist>
      </Field>
      <Field label="Serideki sırası">
        <input inputMode="decimal" className={inputClass} value={seriesIndex} placeholder="1, 2, 2.5…" disabled={!series.trim()} onChange={(e) => onChange({ seriesIndex: e.target.value })} />
      </Field>
      <div className="col-span-full">
        <Field label="Etiketler, virgülle">
          <input className={inputClass} value={tags} placeholder="polisiye, ödev, imzalı" onChange={(e) => onChange({ tags: e.target.value })} />
          {suggestions.length > 0 && (
            <span className="flex flex-wrap gap-1.5 pt-1 font-normal">
              {suggestions.map((t) => (
                <button key={t.id} type="button" className="rounded-full bg-subtle px-2 py-0.5 text-xs text-ink-2 hover:bg-accent-soft"
                  onClick={() => onChange({ tags: [tags.trim().replace(/,$/, ''), t.name].filter(Boolean).join(', ') })}>#{t.name}</button>
              ))}
            </span>
          )}
        </Field>
      </div>
    </>
  )
}

export const splitTags = (v: string) => v.split(',').map((t) => t.trim()).filter(Boolean)

export const toIndex = (v: string) => {
  const n = Number(v.replace(',', '.'))
  return v.trim() === '' || Number.isNaN(n) ? null : n
}
