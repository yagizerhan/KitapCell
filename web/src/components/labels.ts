import type { CopyStatus, ReadingStatus } from '../api/types'

export const roleLabels: Record<string, string> = {
  admin: 'Yönetici',
  librarian: 'Kütüphaneci',
  volunteer: 'Gönüllü',
  member: 'Üye',
}

export const permissionLabels: Record<string, string> = {
  'catalog.write': 'Kitap ekleyip düzenleyebilir',
  'catalog.delete': 'Kitap silebilir',
  'circulation.desk': 'Ödünç masasını kullanabilir',
  'members.read': 'Üyeleri görebilir',
  'members.write': 'Üye ekleyip düzenleyebilir',
  'reports.read': 'Raporları görebilir',
}

export const statusLabels: Record<ReadingStatus, string> = {
  wantToRead: 'Okuyacağım', reading: 'Okuyorum', read: 'Okudum', abandoned: 'Bıraktım',
}


export const copyStatusLabels: Record<CopyStatus, string> = {
  available: 'Rafta', onLoan: 'Ödünçte', onHold: 'Ayırtıldı', lost: 'Kayıp', damaged: 'Hasarlı', withdrawn: 'Kayıttan düşüldü',
}
