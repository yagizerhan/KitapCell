// foliate-js tip bildirimi yok; kullandığımız kadarını tanımlıyoruz.
declare module 'foliate-js/view.js' {
  export class View extends HTMLElement {}
}

declare module 'foliate-js/overlayer.js' {
  export class Overlayer {
    static highlight: unknown
    static underline: unknown
    static outline: unknown
  }
}
