#!/usr/bin/env python3
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from PyQt5.QtCore import QLockFile, QPoint, QPointF, QRectF, QSettings, QSize, QStandardPaths, Qt, QTimer
from PyQt5.QtGui import QColor, QCursor, QFont, QIcon, QPainter, QPen, QPixmap
from PyQt5.QtWidgets import (
    QApplication, QCheckBox, QHBoxLayout, QLabel, QMenu, QPushButton, QSlider,
    QSystemTrayIcon, QVBoxLayout, QWidget,
)

from sensors import Sensors


NAMES = ("CPU", "GPU", "Disk", "Memory")
SUFFIXES = ("°C", "°C", "%", "%")
GREEN = QColor.fromHsv(135, 160, 246)
BUTTON_STYLE = """
    QPushButton { color: #dedede; border: 0; border-radius: 3px; padding: 1px 2px; }
    QPushButton:hover { background: #414141; }
    QPushButton:focus { border: 1px solid #838383; }
"""


def line(painter, x1, y1, x2, y2):
    painter.drawLine(QPointF(x1, y1), QPointF(x2, y2))


def symbol(painter, name):
    if name == "cpu":
        painter.drawRect(QRectF(4, 4, 8, 8))
        painter.drawRect(QRectF(6.5, 6.5, 3, 3))
        for offset in (6, 10):
            line(painter, offset, 2, offset, 4)
            line(painter, offset, 12, offset, 14)
            line(painter, 2, offset, 4, offset)
            line(painter, 12, offset, 14, offset)
    elif name == "gpu":
        painter.drawRect(QRectF(2.5, 3.5, 11, 8))
        painter.drawEllipse(QRectF(6, 5, 5, 5))
        line(painter, 5, 11.5, 5, 13.5)
        line(painter, 11, 11.5, 11, 13.5)
    elif name == "disk":
        painter.drawRoundedRect(QRectF(2, 3, 12, 10), 1, 1)
        line(painter, 2, 9.5, 14, 9.5)
        line(painter, 5, 11.3, 6, 11.3)
    elif name == "ram":
        painter.drawRect(QRectF(2, 4, 12, 7))
        for offset in (5, 8, 11):
            line(painter, offset, 6, offset, 9)
            line(painter, offset, 11, offset, 13)
    elif name == "settings":
        painter.drawEllipse(QRectF(3, 3, 10, 10))
        painter.drawEllipse(QRectF(6.3, 6.3, 3.4, 3.4))
        for start, end in (((8, 1), (8, 3)), ((1, 8), (3, 8)),
                           ((8, 13), (8, 15)), ((13, 8), (15, 8))):
            line(painter, *start, *end)


def icon(name, size, color, ratio=1):
    pixmap = QPixmap(round(size * ratio), round(size * ratio))
    pixmap.setDevicePixelRatio(ratio)
    pixmap.fill(Qt.transparent)
    painter = QPainter(pixmap)
    painter.setRenderHint(QPainter.Antialiasing)
    painter.scale(size / 16, size / 16)
    painter.setPen(QPen(color, 1.4, Qt.SolidLine, Qt.RoundCap, Qt.RoundJoin))
    symbol(painter, name)
    painter.end()
    return pixmap


def tray_icon():
    pixmap = QPixmap(32, 32)
    pixmap.fill(Qt.transparent)
    painter = QPainter(pixmap)
    painter.setRenderHint(QPainter.Antialiasing)
    painter.setPen(Qt.NoPen)
    painter.setBrush(QColor("#263237"))
    painter.drawEllipse(0, 0, 32, 32)
    painter.setPen(QPen(GREEN, 2.4, Qt.SolidLine, Qt.RoundCap, Qt.RoundJoin))
    points = ((5, 17), (10, 17), (14, 9), (18, 23), (22, 15), (27, 15))
    for start, end in zip(points, points[1:]):
        line(painter, *start, *end)
    painter.end()
    return QIcon(pixmap)


def button(text, label):
    control = QPushButton(text)
    control.setAccessibleName(label)
    control.setToolTip(label)
    control.setCursor(Qt.PointingHandCursor)
    control.setStyleSheet(BUTTON_STYLE)
    return control


def clamp(value, lower, upper):
    return max(lower, min(value, upper))


class Metrics(QWidget):
    def __init__(self):
        super().__init__()
        layout = QVBoxLayout(self)
        layout.setContentsMargins(0, 0, 0, 0)
        layout.setSpacing(0)
        self.rows = []
        for name in NAMES:
            row = QWidget()
            row.setAccessibleName(name)
            row.setFixedHeight(15)
            row_layout = QHBoxLayout(row)
            row_layout.setContentsMargins(0, 0, 0, 0)
            row_layout.setSpacing(4)
            mark = QLabel()
            mark.setFixedWidth(13)
            mark.setAttribute(Qt.WA_TransparentForMouseEvents)
            value = QLabel("—")
            value.setAttribute(Qt.WA_TransparentForMouseEvents)
            value.setFont(QFont(QApplication.font().family(), 9, QFont.Light))
            row_layout.addWidget(mark)
            row_layout.addWidget(value, 1)
            layout.addWidget(row)
            self.rows.append((row, mark, value))
        self.set_hue(135)

    def set_hue(self, hue):
        color = QColor.fromHsv(hue, 160, 246)
        for name, (_, mark, value) in zip(("cpu", "gpu", "disk", "ram"), self.rows):
            mark.setPixmap(icon(name, 13, color, self.devicePixelRatioF()))
            value.setStyleSheet(f"color: {color.name()}")

    def update_values(self, sample):
        for name, suffix, (row, _, value), (reading, detail) in zip(NAMES, SUFFIXES, self.rows, sample):
            text = "—" if reading is None else f"{reading:.0f}{suffix}"
            value.setText(text)
            value.setAccessibleName(f"{name} {text}")
            row.setToolTip(f"{name} · {detail}" if detail else name)


class Surface(QWidget):
    def __init__(self, flags):
        super().__init__(None, flags | Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint)
        self.setAttribute(Qt.WA_TranslucentBackground)
        self.opacity = 100
        self.metrics = Metrics()
        self.layout = QVBoxLayout(self)
        self.layout.setContentsMargins(4, 4, 4, 3)
        self.layout.setSpacing(0)
        self.layout.addWidget(self.metrics)
        self.setStyleSheet("color: #bfbfbf; font-size: 11px")

    def paintEvent(self, event):
        painter = QPainter(self)
        painter.setRenderHint(QPainter.Antialiasing)
        painter.setPen(QColor(83, 83, 83, round(self.opacity * 1.8)))
        painter.setBrush(QColor(39, 39, 39, round(self.opacity * 2.55)))
        painter.drawRoundedRect(QRectF(self.rect()).adjusted(0.5, 0.5, -0.5, -0.5), 6, 6)


class Panel(Surface):
    def __init__(self, controller):
        super().__init__(Qt.Popup)
        self.controller = controller
        self.anchor = QRectF()
        self.setFixedWidth(82)
        self.settings_button = button("", "Settings")
        self.settings_button.setParent(self)
        self.settings_button.setIcon(QIcon(icon("settings", 10, QColor("#c4c4c4"))))
        self.settings_button.setIconSize(QSize(10, 10))
        self.settings_button.setFixedSize(16, 15)
        self.settings_button.clicked.connect(self.toggle_settings)

        self.overlay = QCheckBox("On screen")
        self.overlay.setAccessibleName("Show widget on screen")
        self.overlay.setLayoutDirection(Qt.RightToLeft)
        self.overlay.setFixedHeight(17)
        self.overlay.setStyleSheet("""
            QCheckBox { spacing: 5px; }
            QCheckBox::indicator { width: 9px; height: 9px; border: 1px solid #818181; border-radius: 3px; }
            QCheckBox::indicator:checked { background: #afafaf; }""")
        self.overlay.clicked.connect(controller.show_widget)
        self.layout.addWidget(self.overlay)

        self.options = QWidget()
        options = QVBoxLayout(self.options)
        options.setContentsMargins(0, 3, 0, 0)
        options.setSpacing(0)
        self.add_slider(options, "Transparency", 100, 100 - controller.opacity, controller.set_transparency)
        self.add_slider(options, "Hue", 359, controller.hue, controller.set_hue, spectrum=True)
        position = button("Move widget", "Move widget")
        position.setStyleSheet(BUTTON_STYLE + "QPushButton {text-align: left; text-decoration: underline}")
        position.clicked.connect(self.edit_position)
        options.addWidget(position)
        self.layout.addWidget(self.options)
        self.options.hide()

    @staticmethod
    def add_slider(layout, title, maximum, value, action, spectrum=False):
        layout.addWidget(QLabel(title))
        slider = QSlider(Qt.Horizontal)
        slider.setAccessibleName(title)
        slider.setMaximum(maximum)
        slider.setValue(value)
        slider.setFixedHeight(15)
        track = ("qlineargradient(x1:0, y1:0, x2:1, y2:0, stop:0 #f55, "
                 "stop:0.17 #ff5, stop:0.33 #5f5, stop:0.5 #5ff, stop:0.67 #55f, "
                 "stop:0.83 #f5f, stop:1 #f55)" if spectrum else "#5d5d5d")
        slider.setStyleSheet(f"""
            QSlider::groove:horizontal {{ height: 2px; background: {track}; }}
            QSlider::handle:horizontal {{ width: 8px; margin: -3px 0; border-radius: 4px; background: #bfbfbf; }}
        """)
        slider.valueChanged.connect(action)
        layout.addWidget(slider)

    def resizeEvent(self, event):
        self.settings_button.move(self.width() - 19, 3)

    def toggle_settings(self):
        expanded = not self.options.isVisible()
        self.options.setVisible(expanded)
        self.setFixedWidth(136 if expanded else 82)
        self.adjustSize()
        self.place()

    def edit_position(self):
        self.hide()
        self.controller.widget.begin_edit()

    def open(self, anchor):
        self.anchor = QRectF(anchor)
        self.adjustSize()
        self.place()
        self.show()
        self.raise_()
        self.activateWindow()

    def place(self):
        center = self.anchor.center().toPoint()
        screen = QApplication.screenAt(center) or QApplication.primaryScreen()
        work = screen.availableGeometry()
        x = clamp(center.x() - self.width() // 2, work.left() + 4, work.right() - self.width() - 3)
        above = center.y() - work.top() > work.bottom() - center.y()
        y = int(self.anchor.top()) - self.height() - 4 if above else int(self.anchor.bottom()) + 4
        self.move(x, clamp(y, work.top() + 4, work.bottom() - self.height() - 3))


class DesktopWidget(Surface):
    def __init__(self, controller):
        super().__init__(Qt.Tool | Qt.WindowDoesNotAcceptFocus)
        self.setAttribute(Qt.WA_ShowWithoutActivating)
        self.setFixedWidth(63)
        self.controller = controller
        self.editing = False
        self.drag_origin = None

        self.toolbar = QWidget()
        toolbar = QHBoxLayout(self.toolbar)
        toolbar.setContentsMargins(0, 0, 0, 0)
        toolbar.setSpacing(0)
        confirm = button("✓", "Save position")
        cancel = button("×", "Cancel move")
        confirm.clicked.connect(lambda: self.finish_edit(True))
        cancel.clicked.connect(lambda: self.finish_edit(False))
        toolbar.addWidget(confirm)
        toolbar.addWidget(cancel)
        self.layout.addWidget(self.toolbar)
        self.toolbar.hide()

    def apply_opacity(self):
        opacity = self.controller.opacity
        self.opacity = max(78, opacity) if self.editing else opacity
        self.update()

    def restore_position(self):
        self.adjustSize()
        saved = self.controller.settings.value("position", type=QPoint, defaultValue=QPoint(-10000, -10000))
        screen = QApplication.screenAt(saved + QPoint(self.width() // 2, self.height() // 2))
        work = (screen or QApplication.primaryScreen()).availableGeometry()
        if screen is None:
            saved = QPoint(work.right() - self.width() - 15, work.bottom() - self.height() - 15)
        self.move(clamp(saved.x(), work.left(), work.right() - self.width() + 1),
                  clamp(saved.y(), work.top(), work.bottom() - self.height() + 1))

    def begin_edit(self):
        if self.editing:
            return
        self.editing = True
        self.toolbar.show()
        self.setCursor(Qt.SizeAllCursor)
        self.apply_opacity()
        self.restore_position()
        self.show()

    def finish_edit(self, save):
        self.editing = False
        self.drag_origin = None
        self.toolbar.hide()
        self.unsetCursor()
        self.apply_opacity()
        if save:
            self.controller.settings.setValue("position", self.pos())
            self.controller.show_widget(True)
        else:
            self.controller.show_widget(self.controller.visible)

    def mousePressEvent(self, event):
        if self.editing and event.button() == Qt.LeftButton:
            self.drag_origin = event.globalPos() - self.pos()
            event.accept()

    def mouseMoveEvent(self, event):
        if self.drag_origin is not None:
            self.move(event.globalPos() - self.drag_origin)
            event.accept()

    def mouseReleaseEvent(self, event):
        if event.button() == Qt.LeftButton:
            self.drag_origin = None


class Controller:
    def __init__(self, app):
        self.settings = QSettings("TrayVitals", "TrayVitals")
        self.hue = clamp(self.settings.value("hue", 135, type=int), 0, 359)
        self.opacity = clamp(self.settings.value("opacity", 84, type=int), 0, 100)
        self.visible = self.settings.value("visible", False, type=bool)
        self.widget = DesktopWidget(self)
        self.panel = Panel(self)
        self.tray = QSystemTrayIcon(tray_icon(), app)
        self.tray.setToolTip("System Pulse")
        self.menu = QMenu()
        self.menu.addAction("Open panel", self.show_panel)
        self.menu.addAction("Quit", app.quit)
        self.tray.setContextMenu(self.menu)
        self.tray.activated.connect(self.activate)
        self.tray.show()
        self.set_hue(self.hue)
        self.widget.apply_opacity()
        self.show_widget(self.visible)

        self.sensors = Sensors()
        self.worker = ThreadPoolExecutor(max_workers=1)
        self.pending = self.worker.submit(self.sensors.sample)
        self.timer = QTimer(app)
        self.timer.timeout.connect(self.refresh)
        self.timer.start(1000)
        app.aboutToQuit.connect(self.close)

    def show_widget(self, visible):
        if self.widget.editing:
            self.widget.finish_edit(False)
        self.visible = visible
        self.settings.setValue("visible", visible)
        self.panel.overlay.setChecked(visible)
        if visible:
            self.widget.restore_position()
        self.widget.setVisible(visible)

    def set_hue(self, value):
        self.hue = value
        self.panel.metrics.set_hue(value)
        self.widget.metrics.set_hue(value)
        self.settings.setValue("hue", value)

    def set_transparency(self, value):
        self.opacity = 100 - value
        self.widget.apply_opacity()
        self.settings.setValue("opacity", self.opacity)

    def activate(self, reason):
        if reason == QSystemTrayIcon.Trigger:
            self.show_panel()

    def show_panel(self):
        anchor = self.tray.geometry()
        if not anchor.isValid():
            anchor.moveTopLeft(QCursor.pos())
            anchor.setSize(QSize(1, 1))
        self.panel.open(anchor)

    def refresh(self):
        if self.pending.done():
            sample = self.pending.result()
            self.panel.metrics.update_values(sample)
            self.widget.metrics.update_values(sample)
            self.pending = self.worker.submit(self.sensors.sample)

    def close(self):
        self.timer.stop()
        self.tray.hide()
        self.worker.shutdown(wait=False)
        self.settings.sync()


def main():
    QApplication.setAttribute(Qt.AA_EnableHighDpiScaling)
    app = QApplication(sys.argv)
    app.setQuitOnLastWindowClosed(False)
    if not QSystemTrayIcon.isSystemTrayAvailable():
        print("TrayVitals requires a desktop session with a system tray.", file=sys.stderr)
        return 1
    runtime = QStandardPaths.writableLocation(QStandardPaths.RuntimeLocation)
    if not runtime:
        runtime = str(Path(QSettings("TrayVitals", "TrayVitals").fileName()).parent)
        Path(runtime).mkdir(parents=True, exist_ok=True)
    lock = QLockFile(str(Path(runtime) / "trayvitals.lock"))
    if not lock.tryLock():
        print("TrayVitals is already running or cannot lock its runtime directory.", file=sys.stderr)
        return 1
    controller = Controller(app)
    return app.exec_()


if __name__ == "__main__":
    sys.exit(main())
