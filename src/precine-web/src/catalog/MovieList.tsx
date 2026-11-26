import type { FormEvent } from 'react';
import { Alert, Button, InputField } from '../components/ui';
import { LoadError, Loading } from './States';
import { MovieCard } from './MovieCard';
import { useResource } from './api';
import type { Genre, MoviePage } from './api';
export function MovieList({ query }: {
    query: string;
}) {
    const params = new URLSearchParams(query);
    const genre = useResource<Genre[]>('/api/v1/genres');
    const allowed = ['search', 'genreId', 'format', 'ageRating', 'status'];
    const api = new URLSearchParams();
    for (const key of allowed) {
        const value = params.get(key);
        if (value)
            api.set(key, value);
    }
    const rawPage = Number(params.get('page') ?? 1);
    const page = Number.isInteger(rawPage) && rawPage > 0 ? rawPage : 1;
    api.set('page', String(page));
    api.set('pageSize', '12');
    const result = useResource<MoviePage>(`/api/v1/catalog/movies?${api}`);
    function apply(form: HTMLFormElement) {
        const next = new URLSearchParams();
        const data = new FormData(form);
        for (const key of allowed) {
            const value = String(data.get(key) ?? '').trim();
            if (value)
                next.set(key, value);
        }
        location.assign(`#/movies${next.size ? `?${next}` : ''}`);
    }
    function search(event: FormEvent<HTMLFormElement>) { event.preventDefault(); apply(event.currentTarget); }
    function changePage(value: number) { const next = new URLSearchParams(api); next.delete('pageSize'); next.set('page', String(value)); location.assign(`#/movies?${next}`); }
    const pages = result.data ? Math.ceil(result.data.total / result.data.pageSize) : 0;
    return <>
    <div className="catalog-page-heading"><span className="catalog-eyebrow">TÌM MỘT CÂU CHUYỆN CHO RIÊNG BẠN</span><h1>Khám phá phim.</h1><p>Phim đang chiếu, những cuộc hẹn sắp tới và thế giới bạn muốn khám phá.</p></div>
    <form key={query} className="movie-filters card" onSubmit={search} aria-label="Tìm kiếm và lọc phim"><div className="search-row"><InputField label="Tìm phim theo tên" name="search" defaultValue={params.get('search') ?? ''} maxLength={200} placeholder="Nhập tên phim…"/><Button type="submit">Tìm kiếm</Button></div><div className="filter-row">
      <label>Trạng thái<select name="status" defaultValue={params.get('status') ?? ''} onChange={event => apply(event.currentTarget.form!)}><option value="">Tất cả phim</option><option value="now-showing">Đang chiếu</option><option value="coming-soon">Sắp chiếu</option></select></label>
      <label>Thể loại<select name="genreId" value={params.get('genreId') ?? ''} disabled={genre.loading || !!genre.error} onChange={event => apply(event.currentTarget.form!)}><option value="">{genre.loading ? 'Đang tải thể loại…' : 'Tất cả thể loại'}</option>{genre.data?.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}</select></label>
      <label>Định dạng<select name="format" defaultValue={params.get('format') ?? ''} onChange={event => apply(event.currentTarget.form!)}><option value="">Tất cả định dạng</option>{['2D', '3D', 'IMAX'].map(format => <option key={format}>{format}</option>)}</select></label>
      <label>Phân loại tuổi<select name="ageRating" defaultValue={params.get('ageRating') ?? ''} onChange={event => apply(event.currentTarget.form!)}><option value="">Tất cả độ tuổi</option>{['P', 'K', 'T13', 'T16', 'T18'].map(age => <option key={age}>{age}</option>)}</select></label>
      <a className="button button-link clear-filters" href="#/movies">Xóa bộ lọc</a></div>
      {genre.error && <><Alert tone="error">Không tải được danh sách thể loại.</Alert><Button variant="secondary" onClick={genre.reload}>Tải lại thể loại</Button></>}
    </form>
    {result.loading ? <Loading text="Đang tìm phim phù hợp…"/> : result.error ? <LoadError error={result.error} retry={result.reload}/> : <><div className="results-heading" role="status"><strong>{result.data?.total ?? 0} phim</strong><span>{params.get('search') ? `Kết quả cho “${params.get('search')}”` : 'Danh sách phim tại Precine'}</span></div>{result.data?.items.length ? <div className="movie-grid">{result.data.items.map(movie => <MovieCard key={movie.id} movie={movie}/>)}</div> : <div className="catalog-empty"><span aria-hidden="true">⌕</span><h2>Chưa tìm thấy phim phù hợp.</h2><p>Thử một tên phim khác hoặc bớt điều kiện lọc.</p><a className="button button-secondary" href="#/movies">Xem tất cả phim</a></div>}{pages > 1 && <nav className="pagination" aria-label="Phân trang phim"><Button variant="secondary" disabled={page <= 1} onClick={() => changePage(page - 1)}>← Trước</Button><span>Trang {page} / {pages}</span><Button variant="secondary" disabled={page >= pages} onClick={() => changePage(page + 1)}>Sau →</Button></nav>}</>}
  </>;
}
