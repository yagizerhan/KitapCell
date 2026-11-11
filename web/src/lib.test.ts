import { describe, expect, it } from 'vitest'
import { code128 } from './components/barcode'
import { parseCsv, toMembers } from './lib/csv'
import { extractIsbns } from './lib/isbn'

describe('parseCsv', () => {
  it('ayırıcıyı ilk satırdan seçer ve tırnaklı alanları okur', () => {
    const rows = parseCsv('﻿Ad Soyad;No;Sınıf\r\n"Kaya; Mert";1001;9-A\r\n\r\nElif Demir;1002;"9-""B"""\n')
    expect(rows).toEqual([
      ['Ad Soyad', 'No', 'Sınıf'],
      ['Kaya; Mert', '1001', '9-A'],
      ['Elif Demir', '1002', '9-"B"'],
    ])
  })

  it('virgül ve sekme ayırıcıyı da tanır', () => {
    expect(parseCsv('a,b,c\n1,2,3')).toEqual([['a', 'b', 'c'], ['1', '2', '3']])
    expect(parseCsv('a\tb\n1\t2')).toEqual([['a', 'b'], ['1', '2']])
  })
})

describe('toMembers', () => {
  it('Türkçe başlıkları sütunlara eşler', () => {
    const m = toMembers([['SINIF', 'Öğrenci No', 'Adı Soyadı', 'E-Posta'], ['10-C', '77', 'Zeynep Arslan', 'z@okul.test']])
    expect(m).toEqual([{ displayName: 'Zeynep Arslan', memberNo: '77', className: '10-C', email: 'z@okul.test', role: 'member' }])
  })

  it('başlık yoksa ad, no, sınıf sırasını varsayar', () => {
    const m = toMembers([['Can Öztürk', '12', '11-A']])
    expect(m[0]).toMatchObject({ displayName: 'Can Öztürk', memberNo: '12', className: '11-A', email: null })
  })

  it('rol sütununu tanır', () => {
    const m = toMembers([['Ad', 'Rol'], ['Ayşe', 'Gönüllü'], ['Ali', 'bilinmeyen']])
    expect(m.map((x) => x.role)).toEqual(['volunteer', 'member'])
  })
})

describe('code128', () => {
  it('başlangıç, veri, sağlama ve bitiş sembollerinden oluşur', () => {
    // KC-00001: Start B + 8 karakter + checksum = 10 sembol × 11 modül + bitiş 13 modül
    const modules = code128('KC-00001')
    expect(modules.length).toBe(10 * 11 + 13)
    expect(modules[0]).toBe(true)
    expect(modules[modules.length - 1]).toBe(true)
  })

  it('bilinen sağlama değerini üretir', () => {
    // "PJJ123C": 104 + 48·1 + 42·2 + 42·3 + 17·4 + 18·5 + 19·6 + 35·7 = 879; 879 mod 103 = 55 → desen 311321
    const m = code128('PJJ123C')
    const checksum = m.slice((1 + 7) * 11, (1 + 7) * 11 + 11)
    const widths: number[] = []
    let run = 1
    for (let i = 1; i <= checksum.length; i++) {
      if (i < checksum.length && checksum[i] === checksum[i - 1]) run++
      else { widths.push(run); run = 1 }
    }
    expect(widths.join('')).toBe('311321')
  })

  it('desteklenmeyen karakteri reddeder', () => {
    expect(() => code128('Ş')).toThrow()
  })
})

describe('extractIsbns', () => {
  it('tireli, boşluklu, ISBN-10 ve tekrarları ayıklar', () => {
    const text = ['9789750719387', '978-975-07-0215-4, 0-8044-2957-x', 'çöp 12345', '9789750719387'].join('\n')
    expect(extractIsbns(text)).toEqual(['9789750719387', '9789750702154', '080442957X'])
  })

  it('aynı satırda boşlukla ayrılmış kodları ve boşluklu tek kodu ayırt eder', () => {
    expect(extractIsbns('978-0-451-52493-5 9780441172719 xyz 12')).toEqual(['9780451524935', '9780441172719'])
    expect(extractIsbns('978 975 07 0215 4')).toEqual(['9789750702154'])
  })
})
