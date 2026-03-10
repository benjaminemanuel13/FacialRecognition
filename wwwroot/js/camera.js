// ─────────────────────────────────────────────────────────────────────────────
// camera.js  —  Webcam capture + face overlay for Blazor Face Recognition app
// ─────────────────────────────────────────────────────────────────────────────

let videoEl = null;
let overlayEl = null;
let stream = null;
let captureIntervalId = null;
let dotnetRef = null;
let fps = 0;
let lastFrameTime = 0;

// ── Startup / shutdown ───────────────────────────────────────────────────────

window.cameraInterop = {

    startCamera: async function (videoId, overlayId, dotnetHelper) {
        videoEl = document.getElementById(videoId);
        overlayEl = document.getElementById(overlayId);
        dotnetRef = dotnetHelper;

        if (!videoEl) {
            console.error('[Camera] Video element not found:', videoId);
            return false;
        }
        // overlayEl is optional (enrolment page has no overlay canvas)
        if (!overlayEl) {
            console.info('[Camera] No overlay element found for:', overlayId, '— continuing without overlay.');
        }

        try {
            stream = await navigator.mediaDevices.getUserMedia({
                video: { width: { ideal: 640 }, height: { ideal: 480 }, facingMode: 'user' }
            });
            videoEl.srcObject = stream;
            await new Promise(r => videoEl.onloadedmetadata = r);
            videoEl.play();

            // Size overlay to match video
            videoEl.addEventListener('loadeddata', () => {
                overlayEl.width = videoEl.videoWidth;
                overlayEl.height = videoEl.videoHeight;
            });

            return true;
        } catch (err) {
            console.error('[Camera] getUserMedia error:', err);
            return false;
        }
    },

    stopCamera: function () {
        this.stopCapturing();
        if (stream) {
            stream.getTracks().forEach(t => t.stop());
            stream = null;
        }
        if (videoEl) videoEl.srcObject = null;
    },

    // ── Continuous frame capture ─────────────────────────────────────────────

    startCapturing: function (intervalMs) {
        if (captureIntervalId) clearInterval(captureIntervalId);
        captureIntervalId = setInterval(() => {
            window.cameraInterop._sendFrame();
        }, intervalMs || 100);
    },

    stopCapturing: function () {
        if (captureIntervalId) {
            clearInterval(captureIntervalId);
            captureIntervalId = null;
        }
    },

    _sendFrame: function () {
        if (!videoEl || videoEl.readyState < 2 || !dotnetRef) return;

        const canvas = document.createElement('canvas');
        canvas.width = videoEl.videoWidth;
        canvas.height = videoEl.videoHeight;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(videoEl, 0, 0);
        const base64 = canvas.toDataURL('image/jpeg', 0.6).split(',')[1];

        // Calculate FPS
        const now = performance.now();
        fps = now - lastFrameTime > 0 ? Math.round(1000 / (now - lastFrameTime)) : 0;
        lastFrameTime = now;

        dotnetRef.invokeMethodAsync('OnFrameReady', base64);
    },

    // ── Canvas overlay drawing ───────────────────────────────────────────────

    drawFaces: function (faces) {
        if (!overlayEl) return;

        // Sync canvas size to video
        if (videoEl) {
            overlayEl.width = videoEl.videoWidth;
            overlayEl.height = videoEl.videoHeight;
        }

        const ctx = overlayEl.getContext('2d');
        ctx.clearRect(0, 0, overlayEl.width, overlayEl.height);

        for (const face of faces) {
            const isKnown = face.label !== 'Unknown';
            const color = isKnown ? '#00e676' : '#ff1744';

            // Bounding box
            ctx.strokeStyle = color;
            ctx.lineWidth = 2.5;
            ctx.shadowColor = color;
            ctx.shadowBlur = 8;
            ctx.strokeRect(face.x, face.y, face.w, face.h);

            // Label background
            const label = isKnown
                ? `${face.label} (Dist: ${Math.round(face.confidence)})`
                : 'Unknown';
            ctx.font = 'bold 14px Inter, sans-serif';
            const textWidth = ctx.measureText(label).width;
            const tagHeight = 22;
            const tagY = face.y > tagHeight + 4 ? face.y - tagHeight - 2 : face.y + face.h + 2;

            ctx.fillStyle = isKnown ? 'rgba(0,230,118,0.85)' : 'rgba(255,23,68,0.85)';
            ctx.shadowBlur = 0;
            ctx.fillRect(face.x - 1, tagY, textWidth + 10, tagHeight);

            // Label text
            ctx.fillStyle = '#000';
            ctx.fillText(label, face.x + 4, tagY + 15);
        }
    },

    // ── Enrolment — capture a single sample frame ────────────────────────────

    captureEnrolFrame: function () {
        if (!videoEl || videoEl.readyState < 2) return null;
        const canvas = document.createElement('canvas');
        canvas.width = videoEl.videoWidth;
        canvas.height = videoEl.videoHeight;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(videoEl, 0, 0);
        return canvas.toDataURL('image/jpeg', 0.8).split(',')[1];
    },

    getFps: function () { return fps; }
};
