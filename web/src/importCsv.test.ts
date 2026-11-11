import { describe, expect, it } from 'vitest'
import { toImportRows } from './lib/importCsv'

describe('toImportRows', () => {
  it('Goodreads dışa aktarımını okur', () => {
    const csv = [
      'Book Id,Title,Author,Author l-f,Additional Authors,ISBN,ISBN13,My Rating,Average Rating,Publisher,Binding,Number of Pages,Year Published,Original Publication Year,Date Read,Date Added,Bookshelves,Bookshelves with positions,Exclusive Shelf,My Review,Spoiler,Private Notes,Read Count,Owned Copies',
      '1,"Madonna in a Fur Coat",Sabahattin Ali,"Ali, Sabahattin",,"=""0241293979""","=""9780241293973""",5,4.3,Penguin,Paperback,192,2016,1943,2024/03/01,2023/12/10,"favoriler, read","favoriler (#1)",read,"Çok iyi<br/>kitap",,,2,0',
      '2,Dune,Frank Herbert,"Herbert, Frank",,"","",0,4.2,Ace,Paperback,,,,,2024/01/01,to-read,,to-read,,,,0,0',
    ].join('\n')
    const { source, rows } = toImportRows(csv)
    expect(source).toBe('goodreads')
    expect(rows).toHaveLength(2)
    expect(rows[0]).toMatchObject({
      title: 'Madonna in a Fur Coat', authors: ['Sabahattin Ali'], isbn: '9780241293973', status: 'read', rating: 5,
      review: 'Çok iyi\nkitap', readCount: 2, lists: ['favoriler'], pages: 192, year: 1943,
    })
    expect(new Date(rows[0]!.finishedAt!).getFullYear()).toBe(2024)
    expect(rows[1]).toMatchObject({ status: 'wantToRead', rating: null, isbn: null, finishedAt: null })
  })

  it('StoryGraph dışa aktarımını okur, çeyrek yıldızı yarıma yuvarlar', () => {
    const csv = [
      'Title,Authors,Contributors,ISBN/UID,Format,Read Status,Date Added,Last Date Read,Dates Read,Read Count,Moods,Pace,Star Rating,Review,Tags,Owned?',
      'İnce Memed,Yaşar Kemal,,9789750807149,paperback,read,2023/05/01,2023/06/20,2023/06/01-2023/06/20,1,,,4.25,,okul,No',
      'Tutunamayanlar,Oğuz Atay,,,paperback,did-not-finish,2023/05/01,,,0,,,,,,No',
    ].join('\n')
    const { source, rows } = toImportRows(csv)
    expect(source).toBe('storygraph')
    expect(rows[0]).toMatchObject({ title: 'İnce Memed', status: 'read', rating: 4.5, lists: ['okul'], isbn: '9789750807149' })
    expect(rows[0]!.startedAt).not.toBeNull()
    expect(rows[1]!.status).toBe('abandoned')
  })
})
