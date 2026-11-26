import { useEffect, useState } from 'react';
export type Genre = {
    id: number;
    name: string;
};
export type Movie = {
    id: number;
    title: string;
    director: string;
    cast: string;
    description: string;
    durationMinutes: number;
    ageRatingCode: string;
    posterPath: string | null;
    startDate: string;
    endDate: string;
    formats: string[];
    genres: Genre[];
    basePrice: number;
    revision: number;
};
export type MoviePage = {
    items: Movie[];
    total: number;
    page: number;
    pageSize: number;
};
export type Showtime = {
    id: number;
    movieId: number;
    movieTitle: string;
    roomId: number;
    roomName: string;
    formatCode: string;
    startsAtUtc: string;
    endsAtUtc: string;
    isOpenForSale: boolean;
    state: string;
};
export function useResource<T>(url: string) {
    const [retry, setRetry] = useState(0);
    const key = `${url}:${retry}`;
    const [result, setResult] = useState<{
        key: string;
        data?: T;
        error?: string;
    }>({ key: '' });
    useEffect(() => {
        const controller = new AbortController();
        fetch(url, { signal: controller.signal }).then(async (response) => {
            if (!response.ok)
                throw new Error(response.status === 404 ? 'Không tìm thấy nội dung này. Phim có thể đã được thay đổi hoặc gỡ khỏi danh sách.' : 'Chưa thể tải dữ liệu. Vui lòng thử lại.');
            const data = await response.json() as T;
            if (!controller.signal.aborted)
                setResult({ key, data });
        }).catch(cause => { if (!controller.signal.aborted)
            setResult({ key, error: cause instanceof TypeError ? 'Không thể kết nối hệ thống. Kiểm tra kết nối và thử lại.' : cause instanceof Error ? cause.message : 'Chưa thể tải dữ liệu.' }); });
        return () => controller.abort();
    }, [url, key]);
    return { data: result.key === key ? result.data : undefined, error: result.key === key ? result.error : undefined, loading: result.key !== key, reload: () => setRetry(value => value + 1) };
}
export function movieUrl(id: number) { return `#/movies/${id}`; }
export function dateLabel(value: string) { return new Date(value.slice(0, 10) + 'T12:00:00').toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' }); }
