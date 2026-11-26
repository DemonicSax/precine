export const customerTypes = ['Adult', 'Child', 'Senior', 'Student'] as const;
export type CustomerType = typeof customerTypes[number];
export const typeLabels: Record<CustomerType, string> = { Adult: 'Người lớn', Child: 'Trẻ em', Senior: 'Người cao tuổi', Student: 'HSSV' };
export const specialWarning = 'Bạn đang mua hạng vé đặc biệt dành cho Trẻ em/Người cao tuổi/HSSV. Vui lòng mang theo CCCD hoặc thẻ HSSV có dán ảnh để xác minh trước khi vào rạp. Nhân viên rạp có thể từ chối không cho bạn vào xem nếu không thực hiện đúng quy định này. Trân trọng cảm ơn.';
export type FoodItem = { id: number; categoryId: number; categoryName: string; name: string; description: string; imagePath: string | null; price: number; isHidden: boolean; revision: number };
export type CartItem = { itemId: number; categoryId: number; categoryName: string; name: string; description: string; imagePath: string | null; quantity: number; unitPrice: number; amount: number; isHidden: boolean; revision: number };
export type FoodSnapshot = Omit<CartItem, 'isHidden' | 'revision'>;
export type Promotion = { id: number; name: string; discountPercent: number };
export type SalePage = { items: Sale[]; page: number; pageSize: number; totalCount: number };
export type Quote = { ticketTotal: number; foodTotal: number; foodItems: CartItem[]; promotion: (Promotion & { revision: number }) | null; quoteToken: string; total: number; serverNowUtc: string; expiresAtUtc: string; ageRatingCode: string; items: { seatId: number; code: string; tier: string; customerType: CustomerType; basePrice: number; surcharges: number; factor: number; discountPercent: number; amount: number }[] };
export type Session = { cart: CartItem[]; requiresCartChange: boolean; hiddenItemIds: number[]; customer: { fullName: string; email: string }; transactionCode: string; id: string; showtimeId: number; expiresAtUtc: string; serverNowUtc: string; revision: number; seats: { seatId: number; code: string; tier: string; customerType: CustomerType }[]; quote: Quote | null; requiresAssignmentChange?: boolean };
export type SeatMap = { showtimeId: number; movieId: number; movieTitle: string; roomName: string; formatCode: string; startsAtUtc: string; endsAtUtc: string; ageRatingCode: string; allowsChild: boolean; serverNowUtc: string; isOpenForSale: boolean; seats: { id: number; code: string; rowLetter: string; seatNumber: number; tier: string; state: 'Available' | 'Held' | 'Sold' | 'Mine' }[]; session: Session | null };
export type Sale = { ticketTotal: number; foodTotal: number; foodItems: FoodSnapshot[]; promotion: Promotion | null; customer: { fullName: string; email: string }; transactionCode: string; id: string; sessionId: string; showtimeId: number; paymentMethod: string; channel: string; total: number; completedAtUtc: string; tickets: { id: string; ticketCode: string; seatId: number; seatCode: string; seatTier: string; customerType: CustomerType; movieTitle: string; roomName: string; formatCode: string; ageRatingCode: string; startsAtUtc: string; endsAtUtc: string; amount: number; basePrice: number; surcharges: number; factor: number; discountPercent: number }[] };
const errors: Record<string, string> = {
  FOOD_HIDDEN: 'Món trong giỏ đã ngừng bán. Hãy chủ động bỏ hoặc đổi món trước khi lấy báo giá mới; hạn giữ ghế không đổi.', FOOD_LIMIT: 'Mỗi giao dịch tối đa 99 món F&B.', FOOD_NOT_FOUND: 'Món đã không còn trong danh mục. Hãy tải lại và chọn món khác.',
  HOLD_EXPIRED: 'Đã hết 5 phút giữ ghế. Vui lòng chọn lại từ đầu.', SEAT_UNAVAILABLE: 'Ghế đã có người chọn. Sơ đồ đã được cập nhật.', SEAT_ALREADY_HELD: 'Ghế đã có người chọn.', CUSTOMER_TYPE_NOT_ALLOWED: 'Phim hiện không cho phép vé Trẻ em. Hãy sửa số lượng và gán lại loại vé hợp lệ; ghế vẫn giữ đến hạn cũ.', QUOTE_CHANGED: 'Báo giá đã thay đổi. Kiểm tra báo giá mới và xác nhận lại.', SHOWTIME_CLOSED: 'Suất chiếu đã đóng bán.', REVISION_CONFLICT: 'Phiên đặt vé đã thay đổi ở nơi khác. Vui lòng kiểm tra lại.', DEMO_PAYMENT_FAILED: 'Thanh toán chưa thành công. Ghế vẫn được giữ đến thời hạn cũ.', IDENTITY_CHANGED: 'Phiên đăng nhập đã thay đổi. Vui lòng đăng nhập lại.', IDEMPOTENCY_CONFLICT: 'Yêu cầu thanh toán khác với lần trước. Vui lòng tải lại phiên đặt vé.'
};
export class BookingError extends Error {
  code: string;
  status: number;
  constructor(code: string, status: number) { super(errors[code] ?? (status === 401 ? 'Phiên đăng nhập hết hạn. Vui lòng đăng nhập lại.' : status === 403 ? 'Tài khoản không được phép xem hoặc thực hiện thao tác này.' : status === 404 ? 'Không tìm thấy giao dịch hoặc món được yêu cầu.' : 'Chưa thể thực hiện. Kiểm tra lại thông tin hoặc thử lại.')); this.code = code; this.status = status; }
}
export async function bookingRequest<T>(path: string, token: string, method = 'GET', body?: unknown, revision?: number): Promise<T> {
  const response = await fetch(`/api/v1/booking/${path}`, { method, headers: { Authorization: `Bearer ${token}`, ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}), ...(revision !== undefined ? { 'If-Match': String(revision) } : {}) }, body: body === undefined ? undefined : JSON.stringify(body) });
  if (!response.ok) {
    const problem = await response.json().catch(() => ({})) as { code?: string; title?: string };
    if (response.status === 401) sessionStorage.removeItem('precine.customer.token');
    throw new BookingError(problem.code ?? problem.title ?? '', response.status);
  }
  return response.status === 204 ? undefined as T : await response.json() as T;
}
export function money(value: number) { return `${value.toLocaleString('vi-VN')}đ`; }
export function showtimeLabel(value: string) { return new Date(value).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' }); }

export function showtimeDate(value: string) {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date(value));
}
