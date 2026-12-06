import { Library } from 'lucide-react'

export function BrandMark({ hasLogo, logoStamp, size = 32 }: { hasLogo?: boolean; logoStamp?: string | null; size?: 32 | 40 }) {
  const box = size === 40 ? 'size-10 rounded-[10px]' : 'size-8 rounded-lg'
  if (hasLogo) {
    const src = logoStamp ? `/api/v1/branding/logo?v=${encodeURIComponent(logoStamp)}` : '/api/v1/branding/logo'
    return (
      <span className={`flex shrink-0 items-center justify-center overflow-hidden bg-white p-0.5 ${box}`}>
        <img src={src} alt="" className="size-full object-contain" />
      </span>
    )
  }
  return (
    <span className={`flex shrink-0 items-center justify-center bg-accent text-white ${box}`}>
      <Library size={size === 40 ? 22 : 18} aria-hidden />
    </span>
  )
}
