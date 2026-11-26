import { useState } from 'react';
import { Card } from '../components/ui';
import { movieUrl } from './api';
import type { Movie } from './api';
export function Poster({ movie, decorative = false }: {
    movie: Movie;
    decorative?: boolean;
}) {
    const [failed, setFailed] = useState(false);
    const source = movie.posterPath?.startsWith('/media/') ? movie.posterPath : null;
    return <div className={`poster ${!source || failed ? 'poster-fallback' : ''}`}>{source && !failed ? <img src={source} alt={decorative ? '' : `Poster phim ${movie.title}`} loading="lazy" onError={() => setFailed(true)}/> : <div role={decorative ? undefined : 'img'} aria-label={decorative ? undefined : `Chưa có poster cho ${movie.title}`}><span aria-hidden="true">P</span><strong>{movie.title}</strong><small>PRECINE · CHƯA CÓ POSTER</small></div>}</div>;
}
export function MovieCard({ movie }: {
    movie: Movie;
}) {
    return <Card className="movie-card"><a href={movieUrl(movie.id)} className="movie-card-link" aria-label={`Chi tiết phim ${movie.title}`}><div className="movie-card-image"><Poster key={movie.posterPath} movie={movie} decorative/><span className="age-badge">{movie.ageRatingCode}</span><span className="poster-open" aria-hidden="true">Khám phá phim ↗</span></div><div className="movie-card-info"><h3>{movie.title}</h3><p>{movie.genres.map(genre => genre.name).join(' · ') || 'Chưa có thể loại'}</p><div className="movie-card-meta"><span>{movie.durationMinutes} phút</span><span>{movie.formats.join(' / ')}</span></div></div></a></Card>;
}
