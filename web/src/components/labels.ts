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
