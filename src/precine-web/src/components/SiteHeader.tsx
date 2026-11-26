export function SiteHeader({ active }: {
    active: 'home' | 'movies' | 'account' | 'history';
}) {
    return <header className="site-header"><a href="#/" className="brand" aria-label="Precine trang chủ"><span className="brand-mark">P</span>PRECINE<span className="brand-dot">.</span></a><nav aria-label="Điều hướng chính"><a href="#/" aria-current={active === 'home' ? 'page' : undefined}>Trang chủ</a><a href="#/movies" aria-current={active === 'movies' ? 'page' : undefined}>Phim</a><a href="#/history" aria-current={active === 'history' ? 'page' : undefined}>Vé của tôi</a><a href="#/account" aria-current={active === 'account' ? 'page' : undefined}>Tài khoản</a></nav></header>;
}
