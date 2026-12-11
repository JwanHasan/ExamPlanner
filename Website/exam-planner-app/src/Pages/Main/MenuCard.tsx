import type { MenuItem } from "./menuItems.ts";

interface MenuCardProps {
    item: MenuItem;
    onOpen: (path: string) => void;
}

const MenuCard = ({ item, onOpen }: MenuCardProps) => {
    const Icon = item.icon;
    const { path } = item;

    return (
        <button type="button" className="main-card" disabled={!path} onClick={() => path && onOpen(path)}>
            <span className="main-card-icon">
                <Icon />
            </span>
            <span className="main-card-text">
                <span className="main-card-title">{item.title}</span>
                <span className="main-card-description">{item.description}</span>
                {!path && <span className="main-card-soon">Not available yet</span>}
            </span>
            {path && <span className="main-card-arrow" aria-hidden="true">›</span>}
        </button>
    );
};

export default MenuCard;
