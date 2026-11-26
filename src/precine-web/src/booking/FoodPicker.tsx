import { useResource } from '../catalog/api';
import { Alert, Button } from '../components/ui';
import { money } from './api';
import type { CartItem, FoodItem } from './api';

export function FoodPicker({ cart, disabled, onChange }: { cart: CartItem[]; disabled: boolean; onChange: (id: number, quantity: number) => void }) {
  const catalog = useResource<FoodItem[]>('/api/v1/catalog/food');
  const count = cart.reduce((sum, item) => sum + item.quantity, 0);
  const missing = cart.filter(item => item.isHidden || (catalog.data !== undefined && !catalog.data.some(food => food.id === item.itemId)));
  return <section className="food-picker" aria-labelledby="food-title" data-testid="food-picker">
    <div className="booking-section-heading"><h3 id="food-title">Bắp & nước đi kèm vé</h3><span role="status">{count}/99 món</span></div>
    <p>Tùy chọn · F&B không áp dụng khuyến mãi hoặc hệ số vé. Giá cuối cùng do server xác nhận.</p>
    {catalog.loading ? <Alert>Đang tải món…</Alert> : catalog.error ? <Alert tone="error">{catalog.error}<Button variant="secondary" onClick={catalog.reload}>Thử tải món lại</Button></Alert> : !catalog.data?.length ? <p>Chưa có món đang bán. Bạn vẫn có thể mua vé.</p> : null}
    <div className="food-grid">{(catalog.data ?? []).filter(item => !cart.some(line => line.itemId === item.id && line.isHidden)).map(item => {
      const quantity = cart.find(line => line.itemId === item.id)?.quantity ?? 0;
      return <article className="food-card" key={item.id} data-testid={`food-${item.id}`}>
        {item.imagePath && <img src={item.imagePath} alt="" onError={event => { event.currentTarget.hidden = true; }}/>}<div className="food-details"><span>{item.categoryName}</span><h4>{item.name}</h4><p>{item.description}</p><strong>{money(item.price)}</strong></div>
        <div className="food-quantity"><Button variant="secondary" aria-label={`Bớt ${item.name}`} disabled={disabled || quantity === 0} onClick={() => onChange(item.id, quantity - 1)}>−</Button><label><span className="food-input-label">Số lượng</span><input aria-label={`Số lượng ${item.name}`} type="number" min="0" max={99 - count + quantity} value={quantity} disabled={disabled} onChange={event => { const value = Number(event.target.value); if (Number.isInteger(value) && value >= 0 && count - quantity + value <= 99) onChange(item.id, value); }}/></label><Button variant="secondary" aria-label={`Thêm ${item.name}`} disabled={disabled || count >= 99} onClick={() => onChange(item.id, quantity + 1)}>+</Button></div>
      </article>;
    })}</div>
    {missing.length > 0 && <div className="food-unavailable"><Alert tone="error">Món đã ngừng bán hoặc không còn trong danh mục. Chủ động bỏ món để tiếp tục; thời hạn giữ ghế vẫn giữ nguyên.</Alert>{missing.map(item => <div className="quote-line" key={item.itemId}><span>{item.name} × {item.quantity}</span><Button variant="secondary" disabled={disabled} onClick={() => onChange(item.itemId, 0)}>Bỏ {item.name}</Button></div>)}</div>}
  </section>;
}
