import { createRoot } from 'react-dom/client';
import { BuyerShop } from './BuyerShop';
import './shop.css';

if ('serviceWorker' in navigator) {
  window.addEventListener('load', () => {
    void navigator.serviceWorker.register('/shop/sw.js', { scope: '/shop/' }).catch(() => {
      // ignore registration errors on unsupported origins
    });
  });
}

createRoot(document.getElementById('root')!).render(<BuyerShop />);
