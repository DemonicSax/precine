import { SiteHeader } from '../components/SiteHeader';
import { Alert } from '../components/ui';
import { CatalogHome } from './CatalogHome';
import { MovieList } from './MovieList';
import { MovieDetail } from './MovieDetail';
const year = new Date().getFullYear();
export function CatalogApp({ route }: {
    route: string;
}) {
    const [path, query = ''] = route.split('?');
    const detail = /^\/movies\/(\d+)$/.exec(path);
    return <div className="page catalog-page"><SiteHeader active={path === '/' ? 'home' : 'movies'}/><main id="catalog-main" className="catalog-main">
    {path === '/' ? <CatalogHome /> : path === '/movies' ? <MovieList query={query}/> : detail ? <MovieDetail key={detail[1]} id={Number(detail[1])}/> : <><Alert tone="error">Trang này không tồn tại.</Alert><a className="button button-secondary" href="#/">Về trang chủ</a></>}
    </main><footer>© {year} Precine<span>HỆ THỐNG RẠP PHIM</span></footer></div>;
}
